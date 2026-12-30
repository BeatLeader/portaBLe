using portaBLe.Refresh;
using RatingAPI.Curves;

namespace portaBLe.Balance;

/// <summary>
/// Is each map's acc curve right? (docs/balance-goals.md, goal 5). Worth says how much a map pays against maps of its stars, but
/// not whether its curve pays every level of player the same way. Two parts:
/// - Level: the top players' acc on the map (the mean of the TopScores best nomod accs of players ranked 1 to TopRank) minus its
///   predicted acc, against the median of all maps, in points. Above 0: the top players beat the prediction there more than
///   elsewhere, so the map is easier to acc than its acc rating says and pays its top players more.
/// - Shape: worth fitted on the scores of each rank range alone (WorthMeasure with only those players). Each is against maps of
///   the same stars for the same players, so a map whose curve is right pays every range about the same. Shape = log(1 + worth)
///   of the top ranges (1-1000) minus that of the lower ones (1001-20000): above 0, the curve is too steep at the top for that
///   map (or too flat lower down). Worth off in the same direction for every range is a level error (stars), in opposite
///   directions a curve error.
/// Groups of maps (by stars, predicted acc, slider share, note count, kind) are flagged when their mean is past the tolerance
/// and twice its standard error.
/// </summary>
public static class CurveCheck
{
    /// <summary>SimulatedMaps / StablePlayers: the maps whose level uses simulated scores (ScoreSimulation), and the players simulated</summary>
    public record Report(int LevelMaps, double LevelMedian, int ShapeMaps, List<Group> Groups, List<MapRow> WorstShape,
        List<MapRow> WorstLevel, List<TrendBand> TopAccTrend, int SimulatedMaps = 0, int StablePlayers = 0,
        List<Compensation>? Compensations = null);

    /// <summary>
    /// Do the pass and tech ratings make up for what the Acc AI misses? It predicts fast and tech maps too easy, so their top players
    /// fall short of the predicted acc and get less acc pp; their pass and tech pp should give it back. Maps of 4-13 stars whose
    /// rating (pass, tech or peak ebpm) is in the top or bottom 20% for their predicted acc (against the median of maps predicted
    /// within the same half point: as hard to acc for the Acc AI, faster or more technical):
    /// AccGap: top players' acc minus the predicted acc against all maps, in points (below 0: the Acc AI predicted the map too
    /// easy); against maps of the same stars (the star range's median), as worth: AccPp: what
    /// that does to the top players' acc pp, in % of the map's pp at the predicted acc; PassTechPp: how much more of the map's pp
    /// is pass and tech, in %; Net = AccPp + PassTechPp, the expected result. TopWorth / LowerWorth: the measured result, worth of
    /// ranks 1-1000 / 1001-20000 (0.02 = 2% more than maps of the same stars). Flag: a worth past ShapeTolerance and twice its error.
    /// </summary>
    public record Compensation(string Group, int Maps, double AccGap, double AccPp, double PassTechPp, double Net,
        double TopWorth, double TopError, double LowerWorth, double LowerError, bool Flag);

    /// <summary>LevelGap and its standard error in points, with the simulated scores on the hardest maps (LevelGapActual: the real
    /// scores alone); RankWorth: mean worth of each rank range (RankRanges); Shape and its standard error as log ratios (0.02 = the
    /// top ranges paid 2% more than the lower ones)</summary>
    public record Group(string Feature, string Name, int LevelMaps, double LevelGap, double LevelError, int ShapeMaps, double[] RankWorth,
        double Shape, double ShapeError, bool LevelFlag, bool ShapeFlag, double LevelGapActual = double.NaN);

    public record MapRow(string Id, string Name, string Difficulty, float Stars, float PredictedAcc, double? LevelGap, double?[] RankWorth, double? Shape,
        double? LevelGapActual = null);

    /// <summary>By star range: the median top acc (as in Level, with the simulated scores; ActualTopAcc: the real ones) and predicted
    /// acc, in %</summary>
    public record TrendBand(string Band, int Maps, double TopAcc, double PredictedAcc, double ActualTopAcc = double.NaN);

    public static readonly (string Name, int Low, int High)[] RankRanges =
        [("1-100", 1, 100), ("101-1000", 101, 1000), ("1001-5000", 1001, 5000), ("5001-20000", 5001, 20000)];
    private const int TopRanges = 2;   // the first two are the top, the others the lower ranks

    public const int TopRank = 1000;
    public const int TopScores = 10;
    public static double LevelTolerance { get; set; } = 0.25;
    public static double ShapeTolerance { get; set; } = 0.02;
    private const int MinGroupMaps = 8;
    private const int WorstMaps = 20;
    // Level and worst maps: the extremes are volatile (few scores, the Acc AI less sure)
    private const double WorstMinStars = 4, WorstMaxStars = 13;

    // kinds: BalanceGoals' kinds of maps, by leaderboard id. simulation: the top players' simulated scores on the hardest maps
    public static Report Compute(ScoreSet data, Evaluation e, Dictionary<string, HashSet<string>> kinds, ScoreSimulation.Result? simulation = null)
    {
        int mapCount = data.Maps.Length;
        var actual = Levels(data, e, null);
        var level = simulation == null ? actual : Levels(data, e, simulation);
        double median = Median(actual.Where(v => v.HasValue).Select(v => v!.Value));
        var levelGap = level.Select(v => v is double x ? (x - median) * 100 : (double?)null).ToArray();
        var actualGap = actual.Select(v => v is double x ? (x - median) * 100 : (double?)null).ToArray();

        // Worth of each rank range, as log(1 + worth)
        var rankWorth = new double?[RankRanges.Length][];
        for (int r = 0; r < RankRanges.Length; r++)
        {
            var (_, low, high) = RankRanges[r];
            var players = Enumerable.Range(0, data.PlayerCount).Select(p => e.PlayerRank[p] >= low && e.PlayerRank[p] <= high).ToArray();
            var worth = WorthMeasure.OfMaps(data, e, out _, players);
            rankWorth[r] = worth.Select(w => w is double v && v > -1 ? Math.Log(1 + v) : (double?)null).ToArray();
        }
        var shape = new double?[mapCount];
        for (int m = 0; m < mapCount; m++)
        {
            var top = Enumerable.Range(0, TopRanges).Select(r => rankWorth[r][m]).OfType<double>().ToList();
            var lower = Enumerable.Range(TopRanges, RankRanges.Length - TopRanges).Select(r => rankWorth[r][m]).OfType<double>().ToList();
            if (top.Count > 0 && lower.Count > 0) shape[m] = top.Average() - lower.Average();
        }

        var groups = new List<Group>();
        void AddGroups(string feature, Func<int, double> value, double[] cuts, string unit, string format)
        {
            for (int i = 0; i <= cuts.Length; i++)
            {
                double low = i == 0 ? double.NegativeInfinity : cuts[i - 1], high = i == cuts.Length ? double.PositiveInfinity : cuts[i];
                string name = i == 0 ? $"under {cuts[0].ToString(format)}{unit}"
                    : i == cuts.Length ? $"{low.ToString(format)}{unit}+"
                    : $"{low.ToString(format)}-{high.ToString(format)}{unit}";
                AddGroup(feature, name, m => value(m) >= low && value(m) < high);
            }
        }
        void AddGroup(string feature, string name, Func<int, bool> member)
        {
            var maps = Enumerable.Range(0, mapCount).Where(member).ToList();
            var (levelMean, levelError, levelCount) = MeanError(maps.Select(m => levelGap[m]));
            var (shapeMean, shapeError, shapeCount) = MeanError(maps.Select(m => shape[m]));
            if (levelCount < MinGroupMaps && shapeCount < MinGroupMaps) return;
            var ranks = Enumerable.Range(0, RankRanges.Length)
                .Select(r => MeanError(maps.Select(m => rankWorth[r][m])) is var (mean, _, n) && n > 0 ? Math.Exp(mean) - 1 : double.NaN).ToArray();
            groups.Add(new Group(feature, name, levelCount, levelMean, levelError, shapeCount, ranks, shapeMean, shapeError,
                Flag(levelMean, levelError, levelCount, LevelTolerance), Flag(shapeMean, shapeError, shapeCount, ShapeTolerance),
                MeanError(maps.Select(m => actualGap[m])).Mean));
        }

        AddGroup("All", "all maps", _ => true);
        AddGroups("Stars", m => data.Maps[m].Stars, [4, 6, 8, 10, 12, 13], "", "0");
        AddGroups("Predicted acc", m => data.Maps[m].Leaderboard.PredictedAcc * 100, [96, 97, 98, 98.5, 99], "%", "0.#");
        AddGroups("Slider share", m => SliderShare(data.Maps[m].Leaderboard), [0.1, 0.2, 0.3], "", "0.0");
        AddGroups("Notes", m => data.Maps[m].Leaderboard.NoteCount, [150, 450], "", "0");
        foreach (var (kind, ids) in kinds) AddGroup("Kind", kind, m => ids.Contains(data.Maps[m].Leaderboard.Id));

        MapRow Row(int m)
        {
            var lb = data.Maps[m].Leaderboard;
            return new MapRow(lb.Id, lb.Name, lb.DifficultyName, data.Maps[m].Stars, lb.PredictedAcc, levelGap[m],
                Enumerable.Range(0, RankRanges.Length).Select(r => rankWorth[r][m] is double v ? Math.Exp(v) - 1 : (double?)null).ToArray(), shape[m],
                actualGap[m]);
        }
        bool Usual(int m) => data.Maps[m].Stars >= WorstMinStars && data.Maps[m].Stars < WorstMaxStars;
        var worstShape = Enumerable.Range(0, mapCount).Where(m => shape[m].HasValue && Usual(m))
            .OrderByDescending(m => Math.Abs(shape[m]!.Value)).Take(WorstMaps).Select(Row).ToList();
        var worstLevel = Enumerable.Range(0, mapCount).Where(m => levelGap[m].HasValue && Usual(m))
            .OrderByDescending(m => Math.Abs(levelGap[m]!.Value)).Take(WorstMaps).Select(Row).ToList();

        var trend = Enumerable.Range(0, mapCount).Where(m => level[m].HasValue).GroupBy(m => (int)data.Maps[m].Stars).OrderBy(g => g.Key)
            .Select(g => new TrendBand($"{g.Key}-{g.Key + 1}", g.Count(),
                Median(g.Select(m => (level[m]!.Value + RatingMath.ExpectedAcc(data.Maps[m].Leaderboard)) * 100)),
                Median(g.Select(m => (double)RatingMath.ExpectedAcc(data.Maps[m].Leaderboard) * 100)),
                Median(g.Where(m => actual[m].HasValue).Select(m => (actual[m]!.Value + RatingMath.ExpectedAcc(data.Maps[m].Leaderboard)) * 100)))).ToList();

        return new Report(level.Count(v => v.HasValue), median * 100, shape.Count(v => v.HasValue), groups, worstShape, worstLevel, trend,
            simulation?.Simulated.Count(s => s) ?? 0, simulation?.Trends.Count ?? 0, Compensations(data, level, rankWorth));
    }

    private const double CompensationShare = 0.2;
    private const double PredictedBin = 0.005;

    private static List<Compensation> Compensations(ScoreSet data, double?[] level, double?[][] rankWorth)
    {
        int mapCount = data.Maps.Length;
        var maps = Enumerable.Range(0, mapCount).Where(m => data.Maps[m].IsStandard && level[m].HasValue
            && data.Maps[m].Stars >= WorstMinStars && data.Maps[m].Stars < WorstMaxStars).ToList();

        // Per map: the gap, the acc pp it costs and the pass + tech share, each against the median of its star range
        var gap = new double[mapCount];
        var accPp = new double[mapCount];
        var passTech = new double[mapCount];
        foreach (int m in maps)
        {
            var lb = data.Maps[m].Leaderboard;
            float expected = RatingMath.ExpectedAcc(lb);
            var atPredicted = RatingMath.PpOf(expected, "", lb);
            var atTop = RatingMath.PpOf((float)Math.Min(expected + level[m]!.Value, 1), "", lb);
            gap[m] = level[m]!.Value * 100;
            accPp[m] = atPredicted.Pp > 0 ? (atTop.Acc - atPredicted.Acc) / atPredicted.Pp * 100 : 0;
            passTech[m] = atPredicted.Pp > 0 ? (atPredicted.Pass + atPredicted.Tech) / atPredicted.Pp * 100 : 0;
        }
        var passRatio = new double[mapCount];
        var techRatio = new double[mapCount];
        var ebpmRatio = new double[mapCount];
        // The groups: against maps the Acc AI rates as hard to acc (bins of predicted acc), how much faster or more technical a map is
        foreach (var bin in maps.GroupBy(m => (int)Math.Floor(data.Maps[m].Leaderboard.PredictedAcc / PredictedBin)))
        {
            var list = bin.ToList();
            void Ratio(double[] into, Func<DB.Leaderboard, double> of)
            {
                double median = Median(list.Select(m => of(data.Maps[m].Leaderboard)));
                foreach (int m in list) into[m] = median > 0 ? of(data.Maps[m].Leaderboard) / median : 1;
            }
            Ratio(passRatio, l => l.PassRating); Ratio(techRatio, l => l.TechRating); Ratio(ebpmRatio, l => l.PeakEbpm);
        }
        // The values: the gap against all maps (as the level check), the pp against maps of the same stars (as worth)
        double gapMedian = Median(maps.Select(m => gap[m]));
        foreach (int m in maps) gap[m] -= gapMedian;
        foreach (var band in maps.GroupBy(m => data.Maps[m].StarBand))
        {
            var list = band.ToList();
            void Relative(double[] values) { double median = Median(list.Select(m => values[m])); foreach (int m in list) values[m] -= median; }
            Relative(accPp); Relative(passTech);
        }

        var result = new List<Compensation>();
        void Add(string name, List<int> members)
        {
            if (members.Count < MinGroupMaps) return;
            double? Worth(int m, int from, int to)
            {
                var values = Enumerable.Range(from, to - from).Select(r => rankWorth[r][m]).OfType<double>().ToList();
                return values.Count > 0 ? values.Average() : null;
            }
            var (top, topError, topCount) = MeanError(members.Select(m => Worth(m, 0, TopRanges)));
            var (lower, lowerError, lowerCount) = MeanError(members.Select(m => Worth(m, TopRanges, RankRanges.Length)));
            double accMean = members.Average(m => accPp[m]), passTechMean = members.Average(m => passTech[m]);
            result.Add(new Compensation(name, members.Count, members.Average(m => gap[m]), accMean, passTechMean, accMean + passTechMean,
                Math.Exp(top) - 1, topError, Math.Exp(lower) - 1, lowerError,
                Flag(top, topError, topCount, ShapeTolerance) || Flag(lower, lowerError, lowerCount, ShapeTolerance)));
        }
        void AddSplit(string name, double[] ratio)
        {
            var ordered = maps.OrderBy(m => ratio[m]).ToList();
            int share = (int)(ordered.Count * CompensationShare);
            Add($"{name}: top 20% for their predicted acc", ordered.TakeLast(share).ToList());
            Add($"{name}: bottom 20% for their predicted acc", ordered.Take(share).ToList());
        }
        Add("All 4-13 star maps", maps);
        AddSplit("Pass", passRatio);
        AddSplit("Tech", techRatio);
        AddSplit("Peak ebpm", ebpmRatio);
        return result;
    }

    // Each map's top acc minus its expected acc (RatingMath.ExpectedAcc: the predicted acc less the miss cost) (null: too few top players' nomod scores). simulation: on the maps it covers, each
    // simulated player's acc is the better of their real and simulated one
    private static double?[] Levels(ScoreSet data, Evaluation e, ScoreSimulation.Result? simulation)
    {
        var result = new double?[data.Maps.Length];
        var simulated = simulation?.Scores.GroupBy(s => s.Map).ToDictionary(g => g.Key, g => g.ToDictionary(s => s.Player, s => s.Accuracy));
        Parallel.For(0, data.Maps.Length, m =>
        {
            var lb = data.Maps[m].Leaderboard;
            if (!(lb.PredictedAcc > 0 && lb.PredictedAcc < 1)) return;
            double expected = RatingMath.ExpectedAcc(lb);
            var byPlayer = new Dictionary<int, float>();
            foreach (int s in data.Maps[m].Scores)
            {
                int player = data.ScorePlayer[s];
                int rank = e.PlayerRank[player];
                if (rank >= 1 && rank <= TopRank && data.ScoreModifiers[s].Length == 0 && data.ScoreAcc[s] > 0 && data.ScoreAcc[s] <= 1)
                    byPlayer[player] = Math.Max(byPlayer.GetValueOrDefault(player), data.ScoreAcc[s]);
            }
            if (simulated != null && simulated.TryGetValue(m, out var players))
            {
                foreach (var (player, acc) in players) byPlayer[player] = Math.Max(byPlayer.GetValueOrDefault(player), acc);
            }
            var accs = byPlayer.Values.ToList();
            if (accs.Count < TopScores) return;
            accs.Sort((a, b) => b.CompareTo(a));
            result[m] = accs.Take(TopScores).Average(a => (double)a) - expected;
        });
        return result;
    }

    // Read back from the stored curve: the slider tilt at 1.5 points under the predicted acc (CurveSettings, AccCurve.Build)
    public static double SliderShare(DB.Leaderboard lb)
    {
        var settings = CurveSettings.Current;
        double range = settings.SliderTiltRange;
        if (settings.SliderTilt <= 0 || lb.Curve == null || lb.Curve.Count < 2 || !(lb.PredictedAcc > 0.6 && lb.PredictedAcc < 0.9995)) return 0;
        float acc = (float)(lb.PredictedAcc - settings.SliderTiltAnchor - range);
        // Less the easy lift, which the curve also has there
        double others = AccCurve.LiftOf(acc, new CurveInputs(lb.PredictedAcc, 0, lb.NoteCount));
        double ratio = AccCurve.ValueAt(acc, lb.Curve) / AccCurve.BaseValue(acc) / others;
        double distance = -range * Math.Tanh(1) * 100;
        return ratio > 0 ? Math.Max(0, Math.Log(ratio) / (settings.SliderTilt * distance)) : 0;
    }

    private static bool Flag(double mean, double error, int count, double tolerance) =>
        count >= MinGroupMaps && Math.Abs(mean) > tolerance && Math.Abs(mean) > 2 * error;

    private static (double Mean, double Error, int Count) MeanError(IEnumerable<double?> values)
    {
        var v = values.OfType<double>().ToList();
        if (v.Count == 0) return (double.NaN, double.NaN, 0);
        double mean = v.Average();
        double sd = v.Count > 1 ? Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / (v.Count - 1)) : double.NaN;
        return (mean, sd / Math.Sqrt(v.Count), v.Count);
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? double.NaN : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }
}
