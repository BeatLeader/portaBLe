using portaBLe.DB;
using portaBLe.Refresh;
using System.Diagnostics;
using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// Every score re-scored with a set of multipliers
public sealed record Measurement(ScoreSet Data, Evaluation E, double?[] Worth, BalanceStats Balance);

// What every step of the acc reweighter shares: the scores, the ratings without multipliers, what they're worth, and which maps
// move. Multipliers are in log, one per map (0: none).
public sealed class ReweightContext
{
    // The database, and its ratings without the stored multipliers: each map's, and SS / FS / SF's
    private readonly ScoreSet Loaded;
    private readonly double[] BaseAcc;
    private readonly double[,] BaseModAcc;

    // The maps without multipliers: their stars, and what kind of map they are
    public readonly ScoreSet Unweighted;
    public readonly Measurement Start;
    // Each map's star range without multipliers: each range keeps its own center
    public readonly int[] BaseBand;
    // The part of each map's worth response its acc pp share explains: max(acc share, MinAccShare)
    public readonly double[] Prior;
    // Under MinNotes or MinWorthScores: kept at x1
    public readonly bool[] Pinned;
    // Has a worth and isn't pinned: these maps move
    public readonly bool[] Moves;
    // Each map's bounds (log), the same for every map until ReweightTargets widens some
    public double[] Lowest, Highest;
    private readonly Stopwatch Timer;

    public int MapCount => Loaded.Maps.Length;
    public Leaderboard Leaderboard(int map) => Loaded.Maps[map].Leaderboard;
    // MaxChange's bound (log), the same both ways
    public static double Bound => Applied * -Math.Log(1 - MaxChange);

    public ReweightContext(ScoreSet loaded)
    {
        Loaded = loaded;
        Timer = Stopwatch.StartNew();
        BaseAcc = new double[MapCount];
        BaseModAcc = new double[MapCount, 3];
        for (int i = 0; i < MapCount; i++)
        {
            var lb = Leaderboard(i);
            double stored = RatingMath.AccReweightOf(lb);
            BaseAcc[i] = lb.AccRating / stored;
            if (lb.ModifiersRating is not ModifiersRating mod) continue;
            BaseModAcc[i, 0] = mod.SSAccRating / stored;
            BaseModAcc[i, 1] = mod.FSAccRating / stored;
            BaseModAcc[i, 2] = mod.SFAccRating / stored;
        }
        Unweighted = WithMultipliers(new double[MapCount], null);
        BaseBand = Unweighted.Maps.Select(m => m.StarBand).ToArray();
        Lowest = Enumerable.Repeat(-Bound, MapCount).ToArray();
        Highest = Enumerable.Repeat(Bound, MapCount).ToArray();
        // A map without a predicted acc counts as all acc
        Prior = PpShares.Of(Unweighted).Select(s => Math.Max(s?.Acc ?? 1, MinAccShare)).ToArray();

        Start = Measure(new double[MapCount], false);
        var evidence = WorthMeasure.Evidence(Start.Data, Start.E);
        var lowNotes = loaded.Maps.Select(m => m.Leaderboard.NoteCount > 0 && m.Leaderboard.NoteCount < MinNotes).ToArray();
        var lowEvidence = Start.Worth.Select((w, i) => w != null && evidence[i] < MinWorthScores).ToArray();
        Pinned = lowNotes.Select((p, i) => p || lowEvidence[i]).ToArray();
        Moves = Start.Worth.Select((w, i) => w != null && !Pinned[i]).ToArray();
        Log($"{lowNotes.Count(p => p)} maps under {MinNotes} notes and {lowEvidence.Count(p => p)} with a worth from under {MinWorthScores} scores kept at 1");
    }

    public void Log(FormattableString message) => Console.WriteLine($"Acc reweight: {FormattableString.Invariant(message)} ({Timer.Elapsed:mm\\:ss})");

    // Every score re-scored with these multipliers. baseStars: each map at its stars and star range without multipliers, so
    // that worth follows the map's pp alone
    public Measurement Measure(double[] logM, bool baseStars)
    {
        var data = WithMultipliers(logM, baseStars ? Unweighted : null);
        var e = Evaluation.Of(data);
        var worth = WorthMeasure.OfMaps(data, e, out _);
        return new Measurement(data, e, worth, BalanceMetrics.Measure(data, e, worth, Unweighted));
    }

    // Every score's pp with these multipliers
    public float[] PpWith(double[] logM) => Evaluation.Of(WithMultipliers(logM, null)).Pp;

    // The acc ratings of a map with a multiplier: the map's, then SS / FS / SF's
    public (float Nomod, float SS, float FS, float SF) AccRatings(int map, double logM)
    {
        double m = Math.Exp(logM);
        return ((float)(BaseAcc[map] * m), (float)(BaseModAcc[map, 0] * m), (float)(BaseModAcc[map, 1] * m), (float)(BaseModAcc[map, 2] * m));
    }

    // starsFrom: the stars and star ranges to keep (null: those of the new ratings)
    private ScoreSet WithMultipliers(double[] logM, ScoreSet? starsFrom)
    {
        var maps = new MapInfo[MapCount];
        Parallel.For(0, maps.Length, i =>
        {
            var lb = Leaderboard(i);
            var acc = AccRatings(i, logM[i]);
            var copy = RatingsTransform.Copy(lb, lb.PassRating, lb.TechRating, acc.Nomod);
            if (lb.ModifiersRating is ModifiersRating mod)
            {
                copy.ModifiersRating = RatingsTransform.Copy(mod,
                    (mod.SSPassRating, mod.SSTechRating, acc.SS), (mod.FSPassRating, mod.FSTechRating, acc.FS), (mod.SFPassRating, mod.SFTechRating, acc.SF));
            }
            float stars = starsFrom?.Maps[i].Stars ?? RatingMath.StarsOf(copy);
            maps[i] = new MapInfo { Leaderboard = copy, Stars = stars, StarBand = StarRanges.Of(stars), Scores = Loaded.Maps[i].Scores };
        });
        return Loaded.WithMaps(maps);
    }

    // The multipliers with each star range's median map back at x1, within the maps' bounds. maps: those that move, the others
    // are x1. Median rather than mean (log): what only moves one way (low star tolerance, limiters) shifts the mean, and
    // removing that would move every map of the range.
    public double[] Center(double[] logM, bool[] maps)
    {
        var medians = BandMedians(logM, maps);
        return logM.Select((v, i) => maps[i] ? Bounded(i, v - medians[BaseBand[i]]) : 0).ToArray();
    }

    // Each star range's median multiplier
    public Dictionary<int, double> BandMedians(double[] logM, bool[] maps)
    {
        return Enumerable.Range(0, logM.Length).Where(i => maps[i]).GroupBy(i => BaseBand[i]).ToDictionary(g => g.Key, g =>
        {
            var sorted = g.Select(i => logM[i]).OrderBy(v => v).ToList();
            int n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
        });
    }

    public double Bounded(int map, double logM) => Math.Clamp(logM, Lowest[map], Highest[map]);

    // Per map, what tells its kind: pass and tech pp shares, predicted acc, OneSaber, then one indicator per star range (which
    // also stand for the intercept)
    public double[][] KindFeatures()
    {
        var data = Unweighted;
        int mapCount = data.Maps.Length;
        var bands = BaseBand.Distinct().OrderBy(b => b).ToList();
        var features = new double[mapCount][];
        Parallel.For(0, mapCount, m =>
        {
            var lb = data.Maps[m].Leaderboard;
            var shares = PpShares.Of(lb) ?? default;
            var row = new List<double> { shares.Pass, shares.Tech, lb.PredictedAcc * 100, data.Maps[m].IsOneSaber ? 1 : 0 };
            foreach (var b in bands) row.Add(BaseBand[m] == b ? 1 : 0);
            features[m] = row.ToArray();
        });
        return features;
    }

    // Per map, one indicator per star range
    public double[][] BandFeatures()
    {
        var bands = BaseBand.Distinct().OrderBy(b => b).ToList();
        return BaseBand.Select(band => bands.Select(b => band == b ? 1.0 : 0.0).ToArray()).ToArray();
    }
}
