using System.Text.Json;
using portaBLe.Refresh;

namespace portaBLe.Balance;

/// <summary>
/// Checks of the balance goals that worth (docs/worth.md) can't see, for the Balance Goals page (docs/balance-goals.md):
/// 1. every map is worth something to someone, 2. pp rises with the stars a player plays, 3. the realistic ceiling is the same
/// for every kind of map and star range, and pp relative to the player's own level by accuracy. Kinds of maps come from their
/// ratings and their scores' pp, never from the tags or the players' styles.
/// </summary>
public static class BalanceGoals
{
    // ExpectedAcc: RatingMath.ExpectedAcc (the predicted acc less the miss cost), 0 without a prediction
    public record MapInput(string Id, string Name, string Difficulty, float Stars, float PeakEbpm, float ExpectedAcc = 0);

    public record ScoreInput(string PlayerId, int Map, float Pp, float AccPp, float TechPp, float PassPp, float Accuracy, bool Nomod);

    // ---- The report ----------------------------------------------------------------------------------------------------------

    public record Report(DateTime Computed, int Maps, int Scores, int Players, List<MapUseBand> MapUse, List<LeastUsedMap> LeastUsed,
        List<ProgressionBand> Progression, List<KindCeiling> KindCeilings, List<LevelCell> Levels,
        CurveCheck.Report? Curve = null, EliteCheck.Report? Elite = null,
        SpeedCheck.Report? Speed = null);

    /// <summary>Goal 1, by star range: how many players have the maps in their top 20 (near their level: within NearLevelStars)</summary>
    public record MapUseBand(string Band, int Maps, int InNobodysTop20, int InFewerThan5Top20, double MedianTop20,
        int NobodyNearLevel, double MedianNearLevel);

    public record LeastUsedMap(string Id, string Name, string Difficulty, float Stars, int Top20, int NearLevelTop20);

    /// <summary>Goal 2, by rank: per player, the rank correlation of stars and pp over their scores, each weighted as in their total pp (WeightDecay^position), and pp per star</summary>
    public record ProgressionBand(string Ranks, int Players, double MedianCorrelation, double ShareRising, double ShareFlat, double MedianPpPerStar);

    /// <summary>
    /// Goal 3, by kind of map (6+ stars): the best players' mean of their 20 best plays there, against random sets of as many
    /// 6+ star maps of the same stars (a specialist of a kind with fewer maps has less to choose from, and the ceiling depends on
    /// the stars)
    /// </summary>
    public record KindCeiling(string Kind, string Rule, int Maps, double TopSpecialists, double Specialist100, double SameCountTop, double SameCount100);

    /// <summary>pp / the player's own 10th best against all plays at the same error ratio and half star, nomod plays on 7+ star maps of
    /// players ranked 1 to LevelMaxRank</summary>
    public record LevelCell(string Kind, string Accuracy, int Scores, double Median, double P90);

    // ---- Settings ------------------------------------------------------------------------------------------------------------

    public const int TopPlays = 20;
    public const double NearLevelStars = 1.5;
    public const int ProgressionMinScores = 50;
    // A player's weighted correlation above which their pp clearly rises, and under which it's flat: the same shares of Prod's
    // players ranked 1-20,000 (69% and 4%, db-20270102000153-5570) as 0.5 and 0.2 gave unweighted
    public const double ProgressionRising = 0.3, ProgressionFlat = 0;
    public const int CeilingPlays = 20;
    public const int TopPlayers = 10;
    public const double KindMinStars = 6;
    public const double KindShare = 0.2;
    public const int SameCountDraws = 5;
    public const double LevelMinStars = 7;
    public const int LevelMaxRank = 20000;
    public const int LevelPlay = 10;

    private static readonly (string Name, double Low, double High)[] UseBands =
        [("0-4", 0, 4), ("4-7", 4, 7), ("7-10", 7, 10), ("10-13", 10, 13), ("13+", 13, 99)];
    private static readonly (string Name, int Low, int High)[] RankBands =
        [("1-100", 1, 100), ("101-1000", 101, 1000), ("1001-5000", 1001, 5000), ("5001-20000", 5001, 20000), ("20001+", 20001, int.MaxValue)];
    // Goal 4's groups, by error ratio: the play's error (1 - acc) over the expected error (1 - expected acc). Under 1, better than
    // the Acc AI expects. Raw acc would mix maps: 96% is a top score on one map and a poor one on another.
    private static readonly (string Name, double Low, double High)[] AccBands =
        [("error under 0.8x", 0, 0.8), ("0.8-1x", 0.8, 1), ("1-1.25x", 1, 1.25), ("1.25-1.6x", 1.25, 1.6), ("1.6-2x", 1.6, 2), ("2x+", 2, double.PositiveInfinity)];

    public static Report Compute(List<MapInput> maps, List<ScoreInput> scores, Dictionary<string, int> ranks)
    {
        // Each player's scores, best first
        var players = scores.Where(s => s.Pp > 0).GroupBy(s => s.PlayerId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Pp).ToList());

        // Level: median stars of the player's best plays
        var level = players.Where(p => p.Value.Count >= TopPlays)
            .ToDictionary(p => p.Key, p => Median(p.Value.Take(TopPlays).Select(s => (double)maps[s.Map].Stars)));

        var kinds = Kinds(maps, scores);
        return new Report(DateTime.UtcNow, maps.Count, scores.Count, players.Count,
            MapUse(maps, players, level, out var leastUsed), leastUsed,
            Progression(maps, players, ranks),
            KindCeilings(maps, players, kinds),
            Levels(maps, players, ranks, kinds));
    }

    // ---- Goal 1 --------------------------------------------------------------------------------------------------------------

    private static List<MapUseBand> MapUse(List<MapInput> maps, Dictionary<string, List<ScoreInput>> players, Dictionary<string, double> level,
        out List<LeastUsedMap> leastUsed)
    {
        var top20 = new int[maps.Count];
        var near = new int[maps.Count];
        foreach (var (player, list) in players)
        {
            bool hasLevel = level.TryGetValue(player, out double playerLevel);
            foreach (var score in list.Take(TopPlays))
            {
                top20[score.Map]++;
                if (hasLevel && Math.Abs(maps[score.Map].Stars - playerLevel) <= NearLevelStars) near[score.Map]++;
            }
        }

        leastUsed = Enumerable.Range(0, maps.Count).OrderBy(i => near[i]).ThenBy(i => top20[i]).Take(25)
            .Select(i => new LeastUsedMap(maps[i].Id, maps[i].Name, maps[i].Difficulty, maps[i].Stars, top20[i], near[i])).ToList();

        return UseBands.Append(("All", 0, 99)).Select(band =>
        {
            var inBand = Enumerable.Range(0, maps.Count).Where(i => maps[i].Stars >= band.Item2 && maps[i].Stars < band.Item3).ToList();
            return new MapUseBand(band.Item1, inBand.Count, inBand.Count(i => top20[i] == 0), inBand.Count(i => top20[i] < 5),
                Median(inBand.Select(i => (double)top20[i])), inBand.Count(i => near[i] == 0), Median(inBand.Select(i => (double)near[i])));
        }).ToList();
    }

    // ---- Goal 2 --------------------------------------------------------------------------------------------------------------

    private static List<ProgressionBand> Progression(List<MapInput> maps, Dictionary<string, List<ScoreInput>> players, Dictionary<string, int> ranks)
    {
        var byBand = RankBands.ToDictionary(b => b.Name, _ => new List<(double Correlation, double Slope)>());
        foreach (var (player, list) in players)
        {
            if (list.Count < ProgressionMinScores || !ranks.TryGetValue(player, out int rank) || rank <= 0) continue;
            var stars = list.Select(s => (double)maps[s.Map].Stars).ToArray();
            var pp = list.Select(s => (double)s.Pp).ToArray();
            if (StandardDeviation(stars) < 0.3) continue;
            // Each score weighted as in the player's total (the list is best first): unweighted, the old low effort plays deep in
            // the list, which barely count in pp, decided it (a flatter curve on easy maps lowered ranks 101-1000 from 0.637 to
            // 0.593, while raising it on their best 100 plays)
            var weights = Enumerable.Range(0, list.Count).Select(i => Math.Pow(ScoresPlayersRefresh.WeightDecay, i)).ToArray();
            var band = RankBands.First(b => rank >= b.Low && rank <= b.High).Name;
            byBand[band].Add((WeightedSpearman(stars, pp, weights), Slope(stars, pp)));
        }
        return RankBands.Select(b =>
        {
            var v = byBand[b.Name];
            return new ProgressionBand(b.Name, v.Count, Median(v.Select(x => x.Correlation)),
                v.Count > 0 ? v.Count(x => x.Correlation > ProgressionRising) / (double)v.Count : 0,
                v.Count > 0 ? v.Count(x => x.Correlation < ProgressionFlat) / (double)v.Count : 0,
                Median(v.Select(x => x.Slope)));
        }).ToList();
    }

    // ---- Goal 3 --------------------------------------------------------------------------------------------------------------

    private record Kind(string Name, string Rule, HashSet<int> Maps);

    // The kinds of maps (by leaderboard id), as the ceiling checks make them
    public static Dictionary<string, HashSet<string>> KindIds(List<MapInput> maps, List<ScoreInput> scores) =>
        Kinds(maps, scores).ToDictionary(k => k.Name, k => k.Maps.Select(i => maps[i].Id).ToHashSet());

    // Top KindShare of the 6+ star maps by their nomod scores' median share of tech, acc and pass pp, and by peak ebpm
    private static List<Kind> Kinds(List<MapInput> maps, List<ScoreInput> scores)
    {
        var shares = scores.Where(s => s.Nomod && s.Pp > 0 && maps[s.Map].Stars >= KindMinStars).GroupBy(s => s.Map)
            .ToDictionary(g => g.Key, g =>
            {
                double total(ScoreInput s) => s.AccPp + s.TechPp + s.PassPp;
                return (Tech: Median(g.Select(s => s.TechPp / total(s))), Acc: Median(g.Select(s => s.AccPp / total(s))),
                    Pass: Median(g.Select(s => s.PassPp / total(s))));
            });
        var hard = shares.Keys.ToList();

        Kind Top(string name, string rule, Func<int, double> value)
        {
            var sorted = hard.OrderByDescending(value).ToList();
            return new Kind(name, rule, sorted.Take((int)Math.Round(sorted.Count * KindShare)).ToHashSet());
        }
        var kinds = new List<Kind>
        {
            Top("Tech-heavy", "highest share of tech pp", i => shares[i].Tech),
            Top("Acc-heavy", "highest share of acc pp", i => shares[i].Acc),
            Top("Pass-heavy", "highest share of pass pp", i => shares[i].Pass),
            Top("Fast", "highest peak ebpm", i => maps[i].PeakEbpm),
        };
        var any = kinds.SelectMany(k => k.Maps).ToHashSet();
        kinds.Add(new Kind("None of these", "the other maps", hard.Where(i => !any.Contains(i)).ToHashSet()));
        kinds.Add(new Kind($"All {KindMinStars}+ stars", "every map", hard.ToHashSet()));
        return kinds;
    }

    private static List<KindCeiling> KindCeilings(List<MapInput> maps, Dictionary<string, List<ScoreInput>> players, List<Kind> kinds)
    {
        // 6+ star maps by half star: the ceiling depends on the stars, and each kind has its own mix of them
        int Bin(int map) => (int)(maps[map].Stars * 2);
        var bins = kinds[^1].Maps.Order().GroupBy(Bin).ToDictionary(g => g.Key, g => g.ToList());
        return kinds.Select(kind =>
        {
            var specialists = Specialists(players, s => kind.Maps.Contains(s.Map), CeilingPlays);
            // As many random 6+ star maps of the same stars, half star by half star
            var counts = kind.Maps.GroupBy(Bin).ToDictionary(g => g.Key, g => g.Count());
            var random = new Random(kind.Maps.Count);
            bool sameMaps = counts.All(c => c.Value == bins[c.Key].Count);
            var draws = Enumerable.Range(0, sameMaps ? 1 : SameCountDraws).Select(_ =>
            {
                var subset = counts.SelectMany(c => bins[c.Key].OrderBy(_ => random.Next()).Take(c.Value)).ToHashSet();
                var drawn = Specialists(players, s => subset.Contains(s.Map), CeilingPlays);
                return (Top: TopMean(drawn), At100: At(drawn, 100));
            }).ToList();
            return new KindCeiling(kind.Name, kind.Rule, kind.Maps.Count, TopMean(specialists), At(specialists, 100),
                draws.Average(d => d.Top), draws.Average(d => d.At100));
        }).ToList();
    }

    // Each player's mean of their best plays among the scores that match, best players first (players with enough plays)
    private static List<double> Specialists(Dictionary<string, List<ScoreInput>> players, Func<ScoreInput, bool> match, int plays)
    {
        var means = new List<double>();
        foreach (var list in players.Values)
        {
            double sum = 0;
            int count = 0;
            foreach (var score in list)
            {
                if (!match(score)) continue;
                sum += score.Pp;
                if (++count == plays) break;
            }
            if (count == plays) means.Add(sum / plays);
        }
        means.Sort((a, b) => b.CompareTo(a));
        return means;
    }

    private static double TopMean(List<double> sorted) => sorted.Count > 0 ? sorted.Take(TopPlayers).Average() : 0;

    private static double At(List<double> sorted, int position) => sorted.Count >= position ? sorted[position - 1] : double.NaN;

    // ---- pp against the player's own level --------------------------------------------------------------------------------------

    // Each play's pp / the player's own LevelPlay-th best, over the median of all plays at the same error ratio and the same
    // half star: kinds of maps don't have the same stars, and harder maps pay more against a player's level by design
    private static List<LevelCell> Levels(List<MapInput> maps, Dictionary<string, List<ScoreInput>> players, Dictionary<string, int> ranks, List<Kind> kinds)
    {
        var plays = new List<(int Map, int Band, int Half, double Value)>();
        foreach (var (player, list) in players)
        {
            if (list.Count < 2 * LevelPlay || !ranks.TryGetValue(player, out int rank) || rank <= 0 || rank > LevelMaxRank) continue;
            double reference = list[LevelPlay - 1].Pp;
            foreach (var score in list)
            {
                var map = maps[score.Map];
                if (!score.Nomod || map.Stars < LevelMinStars || !(map.ExpectedAcc > 0 && map.ExpectedAcc < 1) || !(score.Accuracy > 0)) continue;
                double ratio = (1 - score.Accuracy) / (1 - map.ExpectedAcc);
                int band = Array.FindIndex(AccBands, b => ratio >= b.Low && ratio < b.High);
                plays.Add((score.Map, band, (int)(map.Stars * 2), score.Pp / reference));
            }
        }
        var typical = plays.GroupBy(p => (p.Band, p.Half)).ToDictionary(g => g.Key, g => Median(g.Select(p => p.Value)));
        var ratios = kinds.ToDictionary(k => k.Name, _ => AccBands.Select(_ => new List<double>()).ToArray());
        foreach (var play in plays)
        {
            double value = play.Value / typical[(play.Band, play.Half)];
            foreach (var kind in kinds)
            {
                if (kind.Maps.Contains(play.Map)) ratios[kind.Name][play.Band].Add(value);
            }
        }
        return kinds.SelectMany(kind => AccBands.Select((band, i) =>
        {
            var v = ratios[kind.Name][i];
            v.Sort();
            return new LevelCell(kind.Name, band.Name, v.Count, Quantile(v, 0.5), Quantile(v, 0.9));
        })).ToList();
    }

    // ---- Statistics ------------------------------------------------------------------------------------------------------------

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).Order().ToList();
        return Quantile(sorted, 0.5);
    }

    private static double Quantile(List<double> sorted, double q)
    {
        if (sorted.Count == 0) return double.NaN;
        double position = q * (sorted.Count - 1);
        int low = (int)Math.Floor(position);
        int high = Math.Min(low + 1, sorted.Count - 1);
        return sorted[low] + (sorted[high] - sorted[low]) * (position - low);
    }

    private static double StandardDeviation(double[] x)
    {
        double mean = x.Average();
        return Math.Sqrt(x.Sum(v => (v - mean) * (v - mean)) / x.Length);
    }

    private static double Slope(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        double sxx = 0, sxy = 0;
        for (int i = 0; i < x.Length; i++)
        {
            sxx += (x[i] - mx) * (x[i] - mx);
            sxy += (x[i] - mx) * (y[i] - my);
        }
        return sxx > 0 ? sxy / sxx : 0;
    }

    // Rank correlation, ties at their mean rank
    public static double Spearman(double[] x, double[] y) => Pearson(Ranks(x), Ranks(y));

    // Spearman with each pair weighted: the weighted Pearson correlation of the ranks
    public static double WeightedSpearman(double[] x, double[] y, double[] weights)
    {
        double[] rx = Ranks(x), ry = Ranks(y);
        double sw = weights.Sum();
        if (sw <= 0) return double.NaN;
        double mx = 0, my = 0;
        for (int i = 0; i < rx.Length; i++) { mx += weights[i] * rx[i]; my += weights[i] * ry[i]; }
        mx /= sw; my /= sw;
        double sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < rx.Length; i++)
        {
            double dx = rx[i] - mx, dy = ry[i] - my;
            sxy += weights[i] * dx * dy; sxx += weights[i] * dx * dx; syy += weights[i] * dy * dy;
        }
        return sxx > 0 && syy > 0 ? sxy / Math.Sqrt(sxx * syy) : double.NaN;
    }

    private static double[] Ranks(double[] values)
    {
        var order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
        var ranks = new double[values.Length];
        for (int start = 0; start < order.Length;)
        {
            int end = start;
            while (end + 1 < order.Length && values[order[end + 1]] == values[order[start]]) end++;
            for (int k = start; k <= end; k++) ranks[order[k]] = (start + end) / 2.0;
            start = end + 1;
        }
        return ranks;
    }

    private static double Pearson(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        double sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < x.Length; i++)
        {
            sxy += (x[i] - mx) * (y[i] - my);
            sxx += (x[i] - mx) * (x[i] - mx);
            syy += (y[i] - my) * (y[i] - my);
        }
        return sxx > 0 && syy > 0 ? sxy / Math.Sqrt(sxx * syy) : 0;
    }

    // ---- Storage ---------------------------------------------------------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static string Serialize(Report report) => JsonSerializer.Serialize(report, Json);

    public static Report? Deserialize(string? json) => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<Report>(json, Json);
}
