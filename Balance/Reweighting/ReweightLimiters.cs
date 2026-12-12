using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// What a limiter leaves of a set of multipliers. Cut: the maps it moved. Worth: every map's with them.
public sealed record Limited(ReweightPoint Point, bool[] Cut, double?[] Worth);

// What the reweight may not do to a map, checked at the real stars after the fit. Each limiter measures, cuts the maps past their
// limit and measures again, until none is or its rounds are over: cutting a map moves the others.
public static class ReweightLimiters
{
    // No map's worth goes further from average than WorthLimit, unless it was already there
    public static Limited LimitWorth(ReweightContext context, ReweightPoint kept)
    {
        int mapCount = context.MapCount;
        var start = context.Start.Worth;
        var logM = (double[])kept.LogM.Clone();
        var cut = new bool[mapCount];
        for (int round = 0; ; round++)
        {
            var measured = context.Measure(logM, false);
            var worth = measured.Worth;
            var response = WorthResponse.Measured(context, logM, worth, start, out double global);
            if (!(global > 0)) global = 1;

            int over = 0;
            for (int i = 0; i < mapCount; i++)
            {
                if (context.Pinned[i] || worth[i] is not double w || start[i] is not double s) continue;
                double limit = w > s ? Math.Max(s, WorthLimit) : Math.Min(s, -WorthLimit);
                if (w > s ? w <= limit : w >= limit) continue;
                over++;
                if (round == WorthLimitRounds) continue;
                cut[i] = true;
                // Past its limit by its own multiplier: cut by the part of its worth change (log) it overshot. Otherwise (the others
                // moved it): moved against the overshoot, over its response.
                double moved = Math.Log((1 + w) / (1 + s)), allowed = Math.Log((1 + limit) / (1 + s));
                if (logM[i] * moved > 1e-12) logM[i] *= Math.Clamp(allowed / moved, 0, 1);
                else logM[i] = context.Bounded(i, logM[i] - (moved - allowed) / (global * context.Prior[i] * response[i]));
            }
            context.Log($"worth limiter: round {round}: {over} maps past +-{WorthLimit:0.000}, worth spread {measured.Balance.WorthSpread:0.0000}");
            if (over == 0 || round == WorthLimitRounds) return Result(context, "worth limiter", kept, logM, cut, measured);

            // Each star range's median map is x1 again, by shifting the maps not cut
            var medians = context.BandMedians(logM, context.Moves);
            for (int i = 0; i < mapCount; i++)
                if (context.Moves[i] && !cut[i]) logM[i] = context.Bounded(i, logM[i] - medians[context.BaseBand[i]]);
        }
    }

    // No buff makes a map pay a player more than TopPlayMarginPp over their best other play
    public static Limited LimitTopPlays(ReweightContext context, ReweightPoint kept)
    {
        int mapCount = context.MapCount;
        var logM = (double[])kept.LogM.Clone();
        var cut = new bool[mapCount];
        var startPp = context.Start.E.Pp;
        // Each map's scores that count
        var counted = context.Unweighted.Maps.Select(m => m.Scores.OrderByDescending(s => startPp[s]).Take(TopPlayTopScores).ToArray()).ToArray();
        for (int round = 0; ; round++)
        {
            var measured = context.Measure(logM, false);
            var data = measured.Data;
            var pp = measured.E.Pp;
            var top = TopPlays(data, pp);

            // Each buffed map's multiplier that takes each player past the margin back to it: the TopPlayPlayers-th lowest
            var allowed = new double?[mapCount];
            Parallel.For(0, mapCount, i =>
            {
                if (logM[i] <= 1e-6) return;
                var multipliers = new List<double>();
                foreach (var s in counted[i])
                {
                    int p = data.ScorePlayer[s];
                    if (data.PlayerScores[p].Length < TopPlayMinScores) continue;
                    double other = top[p].Map == i ? top[p].SecondPp : top[p].Pp;
                    double now = pp[s], before = startPp[s], cap = Math.Max(before, other) + TopPlayMarginPp;
                    if (other <= 0 || now <= cap) continue;
                    double response = now > before && before > 0 ? Math.Log(now / before) / logM[i] : 0;
                    multipliers.Add(response <= 0 ? 0 : Math.Max(logM[i] - Math.Log(now / cap) / response, 0));
                }
                if (multipliers.Count >= TopPlayPlayers) allowed[i] = multipliers.OrderBy(v => v).ElementAt(TopPlayPlayers - 1);
            });
            int over = allowed.Count(v => v != null);
            context.Log($"top play limiter: round {round}: {over} buffed maps adding more than {TopPlayMarginPp:0.#}pp over their players' best other play{Examples(context, logM, i => allowed[i] != null)}");
            if (over == 0 || round == TopPlayRounds) return Result(context, "top play limiter", kept, logM, cut, measured);

            for (int i = 0; i < mapCount; i++)
            {
                if (allowed[i] is not double multiplier) continue;
                logM[i] = Math.Min(logM[i], multiplier);
                cut[i] = true;
            }
        }
    }

    // No map is the best play of more than TopPlayShareRatio times the share of players of the maps of its stars
    public static Limited LimitTopPlayShares(ReweightContext context, ReweightPoint kept)
    {
        int mapCount = context.MapCount;
        var logM = (double[])kept.LogM.Clone();
        var cut = new bool[mapCount];
        for (int round = 0; ; round++)
        {
            var measured = context.Measure(logM, false);
            var data = measured.Data;
            var pp = measured.E.Pp;
            var top = TopPlays(data, pp);
            bool Eligible(int p) => data.PlayerScores[p].Length >= TopPlayShareMinScores && top[p].Score >= 0;

            // Each map's eligible players, and those whose best play it is by the margin
            var players = data.Maps.AsParallel().AsOrdered().Select(m => m.Scores.Select(s => data.ScorePlayer[s]).Where(Eligible).Distinct().Count()).ToArray();
            var tops = Enumerable.Range(0, mapCount).Select(_ => new List<int>()).ToArray();
            for (int p = 0; p < data.PlayerCount; p++)
            {
                if (!Eligible(p) || top[p].SecondPp <= 0 || top[p].Pp - top[p].SecondPp < TopPlayMarginPp) continue;
                tops[top[p].Map].Add(p);
            }
            var share = players.Select((n, i) => n > 0 ? (double)tops[i].Count / n : 0).ToArray();
            var counted = Enumerable.Range(0, mapCount).Where(i => players[i] >= TopPlayShareMinPlayers).ToArray();

            // The maps past their share: how many players may keep it as their best play
            var allowed = new int?[mapCount];
            Parallel.For(0, mapCount, i =>
            {
                if (!context.Moves[i] || tops[i].Count < TopPlayShareMinTops) return;
                var near = counted.Where(j => Math.Abs(data.Maps[j].Stars - data.Maps[i].Stars) <= TopPlayShareBandwidth).Select(j => share[j]).OrderBy(v => v).ToList();
                if (near.Count == 0) return;
                double reference = Math.Max(near[near.Count / 2], TopPlayShareFloor);
                int most = Math.Max((int)(TopPlayShareRatio * reference * players[i]), TopPlayShareMinTops - 1);
                if (tops[i].Count > most && logM[i] > context.Lowest[i] + 1e-6) allowed[i] = most;
            });
            int over = allowed.Count(v => v != null);
            context.Log($"top play share limiter: round {round}: {over} maps the best play of more than {TopPlayShareRatio:0.#}x the share of the maps within {TopPlayShareBandwidth:0.#} stars{Examples(context, logM, i => allowed[i] != null)}");
            if (over == 0 || round == TopPlayRounds) return Result(context, "top play share limiter", kept, logM, cut, measured);

            // How each score's pp responds: it only depends on its own map's ratings, so one nerf of every map measures them all
            var probed = context.PpWith(logM.Select(v => v - TopPlayShareProbe).ToArray());
            for (int i = 0; i < mapCount; i++)
            {
                if (allowed[i] is not int most) continue;
                // The cut (log) that takes each player back within the margin of their second best: the (count - most)-th smallest
                // leaves that many
                var needed = tops[i].Select(p =>
                {
                    int s = top[p].Score;
                    double now = pp[s], cap = top[p].SecondPp + TopPlayMarginPp;
                    double response = now > 0 && probed[s] > 0 ? Math.Log(now / probed[s]) / TopPlayShareProbe : 0;
                    return response > 1e-6 ? Math.Log(now / cap) / response : double.MaxValue;
                }).OrderBy(v => v).ToList();
                logM[i] = Math.Max(logM[i] - (needed[tops[i].Count - most - 1] + 1e-3), context.Lowest[i]);
                cut[i] = true;
            }
        }
    }

    // A player's best play, and the pp of their second best. Score and Map -1: no play with pp.
    private readonly record struct TopPlay(int Score, int Map, double Pp, double SecondPp);

    private static TopPlay[] TopPlays(ScoreSet data, float[] pp)
    {
        var top = new TopPlay[data.PlayerCount];
        Parallel.For(0, data.PlayerCount, p =>
        {
            double best = 0, second = 0;
            int score = -1;
            foreach (var s in data.PlayerScores[p])
            {
                double value = pp[s];
                if (value > best) { second = best; best = value; score = s; }
                else if (value > second) second = value;
            }
            top[p] = new TopPlay(score, score >= 0 ? data.ScoreMap[score] : -1, best, second);
        });
        return top;
    }

    private static Limited Result(ReweightContext context, string name, ReweightPoint kept, double[] logM, bool[] cut, Measurement measured)
    {
        var point = kept.With(logM, measured.Balance, BalanceGuard.Ok(context.Start.Balance, measured.Balance));
        context.Log($"{name} cut {cut.Count(c => c)} maps: worth spread {kept.Balance.WorthSpread:0.0000} -> {point.Balance.WorthSpread:0.0000}, mean change {kept.MeanChange * 100:0.0}% -> {point.MeanChange * 100:0.0}%");
        return new Limited(point, cut, measured.Worth);
    }

    private static string Examples(ReweightContext context, double[] logM, Func<int, bool> included)
    {
        var maps = Enumerable.Range(0, logM.Length).Where(included).Take(3)
            .Select(i => FormattableString.Invariant($"{context.Leaderboard(i).Name} {context.Leaderboard(i).DifficultyName} x{Math.Exp(logM[i]):0.000}")).ToList();
        return maps.Count > 0 ? $": {string.Join(", ", maps)}{(maps.Count == 3 ? ", ..." : "")}" : "";
    }
}
