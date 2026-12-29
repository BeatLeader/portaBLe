namespace portaBLe.Balance;

/// <summary>
/// Are the speed modifiers (SS, FS, SF) paid like normal speed? (docs/balance-goals.md, goal 7)
/// - Worth: each map's modifier worth (WorthMeasure.OfItems: the same players' scores against nomod maps of the modifier's stars),
///   by the map's nomod stars, for every player and for the rank ranges. 0: a modifier play pays what a nomod play of the same
///   difficulty for that player does; below 0, the modifier pays less than the effort it takes.
/// - Use: the share of the players' best 20 plays that have the modifier, against the share of all their plays that do. Much
///   higher: players go to the modifier for pp.
/// - Top plays: on maps with both, the top players' (TopRank) best TopScores modifier plays against their best nomod plays, in pp.
///   Only the players who choose the modifier play it, so it's a hint, not a measure.
/// - Prediction: on the same maps, how much acc the top players lose with the modifier (their best TopScores accs, modifier minus
///   nomod) against what the Acc AI predicts (the modifier's predicted acc minus the nomod one), in points. Miss below 0: players
///   lose more than predicted. Flagged past PredictionTolerance and twice its error. Same selection caveat as Top plays.
/// - Tail: each modifier's share of the highest plays (TailPlays, by pp) against its share of the top TailPlayers players' plays.
///   A modifier whose maps the Acc AI rates too hard here and there fills the very top: flagged at TailFactor times its share,
///   with at least TailMin plays.
/// </summary>
public static class SpeedCheck
{
    public static double Tolerance { get; set; } = 0.03;
    private const int MinMaps = 8;
    private const int TopRank = 1000, TopScores = 5;
    private const int BestPlays = 20;

    public static readonly (string Name, int Low, int High)[] Groups =
        [("All players", 1, int.MaxValue), ("Ranks 1-1000", 1, 1000), ("Ranks 1001-20000", 1001, 20000)];

    public static readonly (string Name, double Low, double High)[] StarGroups =
        [("under 4", 0, 4), ("4-6", 4, 6), ("6-8", 6, 8), ("8-10", 8, 10), ("10-13", 10, 13), ("13+", 13, 99)];

    public record Report(List<Cell> Worth, List<Use> Uses, List<Cell> TopPlays, List<Prediction>? Predictions = null, List<Tail>? Tails = null);

    /// <summary>Medians in points over the maps with both: the acc lost with the modifier, actual and predicted; Miss = actual -
    /// predicted (median, its standard error)</summary>
    public record Prediction(string Modifier, string Stars, int Maps, double Actual, double Predicted, double Miss, double Error, bool Flag);

    /// <summary>Shares in %: of the Plays highest plays, of the top players' plays; Count: the modifier's plays among the highest</summary>
    public record Tail(string Modifier, int Plays, int Count, double Share, double BaseShare, bool Flag);

    public static double PredictionTolerance { get; set; } = 0.25;
    public const int TailPlayers = 100;
    public static readonly int[] TailPlays = [30, 100, 1000];
    private const double TailFactor = 2;
    private const int TailMin = 5;

    /// <summary>Mean worth (0.05 = 5% more) of the modifier's maps in the star group, its standard error, and the maps it rests on.
    /// Flag: past Tolerance and twice the error.</summary>
    public record Cell(string Modifier, string Group, string Stars, int Maps, double Value, double Error, bool Flag);

    /// <summary>FS and SF paying less under 4 stars is intended: for the best players they cost no acc there, so they'd be free pp.
    /// Not flagged.</summary>
    public static bool Excused(Cell c) => c.Stars == StarGroups[0].Name && c.Modifier is "FS" or "SF" && c.Value < 0;

    /// <summary>Shares in %: of the best 20 plays, of all plays</summary>
    public record Use(string Modifier, string Ranks, double BestShare, double AllShare);

    public static Report Compute(ScoreSet data, Evaluation e)
    {
        int n = WorthSpeeds.Count, mapCount = data.Maps.Length;
        var worth = new List<Cell>();
        foreach (var (group, low, high) in Groups)
        {
            var players = low == 1 && high == int.MaxValue ? null
                : Enumerable.Range(0, data.PlayerCount).Select(p => e.PlayerRank[p] >= low && e.PlayerRank[p] <= high).ToArray();
            var items = WorthMeasure.OfItems(data, e, out _, players);
            for (int speed = 0; speed < n; speed++)
                foreach (var (stars, sLow, sHigh) in StarGroups)
                {
                    var values = Enumerable.Range(0, mapCount)
                        .Where(m => data.Maps[m].IsStandard && data.Maps[m].Stars >= sLow && data.Maps[m].Stars < sHigh)
                        .Select(m => items[m * n + speed]).OfType<double>().Where(v => v > -1).Select(v => Math.Log(1 + v)).ToList();
                    if (values.Count < MinMaps) continue;
                    var (mean, error) = MeanError(values);
                    double value = Math.Exp(mean) - 1;
                    worth.Add(new Cell(WorthSpeeds.Names[speed], group, stars, values.Count, value, error,
                        Math.Abs(mean) > Tolerance && Math.Abs(mean) > 2 * error));
                }
        }

        var uses = new List<Use>();
        foreach (var (group, low, high) in Groups)
        {
            var best = new long[n];
            var all = new long[n];
            long bestTotal = 0, allTotal = 0;
            for (int p = 0; p < data.PlayerCount; p++)
            {
                if (e.PlayerRank[p] < low || e.PlayerRank[p] > high) continue;
                var scores = data.PlayerScores[p].Where(s => e.Pp[s] > 0).ToList();
                foreach (int s in scores) { all[data.ScorePpSpeed[s]]++; allTotal++; }
                foreach (int s in scores.OrderByDescending(s => e.Pp[s]).Take(BestPlays)) { best[data.ScorePpSpeed[s]]++; bestTotal++; }
            }
            for (int speed = 1; speed < n; speed++)
                uses.Add(new Use(WorthSpeeds.Names[speed], group, 100.0 * best[speed] / Math.Max(bestTotal, 1), 100.0 * all[speed] / Math.Max(allTotal, 1)));
        }

        // Top players' best modifier plays against their best nomod plays on the same map, log ratio of the means
        var ratios = new List<(int Speed, float Stars, double Value)>();
        for (int m = 0; m < mapCount; m++)
        {
            if (!data.Maps[m].IsStandard) continue;
            var bySpeed = data.Maps[m].Scores.Where(s => e.PlayerRank[data.ScorePlayer[s]] is >= 1 and <= TopRank && e.Pp[s] > 0 && data.ScoreSpeed[s] >= 0)
                .GroupBy(s => (int)data.ScoreSpeed[s]).ToDictionary(g => g.Key, g => g.Select(s => (double)e.Pp[s]).OrderByDescending(v => v).Take(TopScores).ToList());
            if (!bySpeed.TryGetValue(0, out var nomod) || nomod.Count < TopScores) continue;
            foreach (var (speed, pps) in bySpeed)
                if (speed > 0 && pps.Count >= TopScores) ratios.Add((speed, data.Maps[m].Stars, Math.Log(pps.Average() / nomod.Average())));
        }
        var top = new List<Cell>();
        for (int speed = 1; speed < n; speed++)
            foreach (var (stars, sLow, sHigh) in StarGroups)
            {
                var values = ratios.Where(r => r.Speed == speed && r.Stars >= sLow && r.Stars < sHigh).Select(r => r.Value).ToList();
                if (values.Count < MinMaps) continue;
                var (mean, error) = MeanError(values);
                top.Add(new Cell(WorthSpeeds.Names[speed], "Ranks 1-1000, best 5", stars, values.Count, Math.Exp(mean) - 1, error, false));
            }

        return new Report(worth, uses, top, Predictions(data, e), Tails(data, e));
    }

    private static List<Prediction> Predictions(ScoreSet data, Evaluation e)
    {
        int n = WorthSpeeds.Count;
        var rows = new List<(int Speed, float Stars, double Actual, double Predicted)>();
        foreach (var map in data.Maps)
        {
            var lb = map.Leaderboard;
            if (!map.IsStandard || lb.ModifiersRating == null || !(lb.PredictedAcc > 0)) continue;
            var accs = map.Scores.Where(s => e.PlayerRank[data.ScorePlayer[s]] is >= 1 and <= TopRank && data.ScoreSpeed[s] >= 0 && data.ScoreAcc[s] is > 0 and <= 1)
                .GroupBy(s => (int)data.ScoreSpeed[s])
                .ToDictionary(g => g.Key, g => g.Select(s => (double)data.ScoreAcc[s]).OrderByDescending(a => a).Take(TopScores).ToList());
            if (!accs.TryGetValue(0, out var nomod) || nomod.Count < TopScores) continue;
            for (int speed = 1; speed < n; speed++)
            {
                if (!accs.TryGetValue(speed, out var with) || with.Count < TopScores) continue;
                var ratings = Refresh.RatingMath.SpeedRatings(lb.ModifiersRating, WorthSpeeds.Names[speed], lb.Curve);
                if (ratings is not { PredictedAcc: > 0 } r) continue;
                rows.Add((speed, map.Stars, (with.Average() - nomod.Average()) * 100, (r.PredictedAcc - lb.PredictedAcc) * 100));
            }
        }
        var result = new List<Prediction>();
        for (int speed = 1; speed < n; speed++)
            foreach (var (stars, low, high) in StarGroups)
            {
                var group = rows.Where(r => r.Speed == speed && r.Stars >= low && r.Stars < high).ToList();
                if (group.Count < MinMaps) continue;
                // The median: a few failed plays (several points under) pulled the mean far down
                var misses = group.Select(r => r.Actual - r.Predicted).ToList();
                double miss = Median(misses), error = 1.2533 * MeanError(misses).Error;
                result.Add(new Prediction(WorthSpeeds.Names[speed], stars, group.Count, Median(group.Select(r => r.Actual)), Median(group.Select(r => r.Predicted)),
                    miss, error, Math.Abs(miss) > PredictionTolerance && Math.Abs(miss) > 2 * error));
            }
        return result;
    }

    private static List<Tail> Tails(ScoreSet data, Evaluation e)
    {
        int n = WorthSpeeds.Count;
        var baseCount = new long[n];
        long baseTotal = 0;
        for (int s = 0; s < e.Pp.Length; s++)
        {
            if (e.PlayerRank[data.ScorePlayer[s]] is < 1 or > TailPlayers || !(e.Pp[s] > 0)) continue;
            baseCount[data.ScorePpSpeed[s]]++;
            baseTotal++;
        }
        var order = Enumerable.Range(0, e.Pp.Length).Where(s => float.IsFinite(e.Pp[s]) && e.Pp[s] > 0)
            .OrderByDescending(s => e.Pp[s]).Take(TailPlays.Max()).ToList();
        var result = new List<Tail>();
        foreach (int plays in TailPlays)
        {
            var top = order.Take(plays).ToList();
            for (int speed = 1; speed < n; speed++)
            {
                int count = top.Count(s => data.ScorePpSpeed[s] == speed);
                double share = 100.0 * count / Math.Max(top.Count, 1), baseShare = 100.0 * baseCount[speed] / Math.Max(baseTotal, 1);
                result.Add(new Tail(WorthSpeeds.Names[speed], top.Count, count, share, baseShare, count >= TailMin && share > TailFactor * baseShare));
            }
        }
        return result;
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? double.NaN : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    private static (double Mean, double Error) MeanError(List<double> values)
    {
        double mean = values.Average();
        double sd = values.Count > 1 ? Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1)) : double.NaN;
        return (mean, sd / Math.Sqrt(values.Count));
    }
}
