using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace portaBLe.Balance;

// Suggests rating constants so that no kind of map is systematically worth more to players than other maps of the same stars.
// The database isn't written to: the constants are applied by hand. The result is shown on the Balance Tuning page.
// docs/worth.md tells what each constant is balanced on.
public static class BalanceTuner
{
    public const string FileName = "balance-tuning.json";

    // The constants the database was rated with: what the tuner starts from
    public static RatingConstants RatedWith { get; set; } = new();

    // A constant stays where it is when its target is already this close to 0, or when the target moves less than MinResponse over
    // the whole range tried: then the zero crossing is far away and noise decides where, which can drag the constant to the edge
    // of its range for a negligible gain
    public static double TargetTolerance { get; set; } = 0.01;
    public static double MinResponse { get; set; } = 0.01;
    // TechWeight balances the average of the tech slopes fit on each rank band's players (BalanceMetrics.TechSlopeByRank)
    // instead of the overall one, which players ranked lower dominate. Costs 4 more worth fits per candidate.
    public static bool TechByRank { get; set; } = true;

    private const int MinOneSaberMaps = 10;   // under: the OneSaber nerf isn't tuned

    public static async Task Run(AppContext dbContext, string webRootPath, int rounds = 2)
    {
        var ratedWith = RatedWith;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Console.WriteLine($"Balance tuning: loading scores (rated with {ratedWith}, worth measure {WorthMeasure.Label})...");
        var data = await ScoreSet.Load(dbContext);
        Console.WriteLine($"Balance tuning: {data.Maps.Length} leaderboards, {data.ScoreMap.Length} scores, {data.PlayerCount} players loaded in {timer.Elapsed:mm\\:ss}");

        var reference = RatingsTransform.Reference(data, ratedWith);
        var result = new BalanceTuningResult
        {
            GeneratedAt = DateTime.UtcNow,
            RatedWith = ratedWith.Clone(),
            OneSaberMaps = data.Maps.Count(m => m.IsOneSaber),
            WorthMeasure = WorthMeasure.Label,
        };
        result.Current = RatingsTransform.Measure(data, ratedWith, ratedWith, reference);
        Console.WriteLine($"Balance tuning: in code: {BalanceMetrics.Describe(result.Current.Balance)}");
        Console.WriteLine($"Balance tuning: in code: {BalanceMetrics.Describe(result.Current.Shortfall)}");

        var best = ratedWith.Clone();
        for (int round = 1; round <= rounds; round++)
        {
            foreach (var knob in Knobs)
            {
                if (knob.Name == nameof(RatingConstants.OneSaberNerf) && result.OneSaberMaps < MinOneSaberMaps) continue;

                var sweep = new KnobSweep { Knob = knob.Name, Target = knob.TargetLabel, Round = round };
                foreach (var value in knob.Grid(knob.Get(best), round))
                {
                    var constants = best.Clone();
                    knob.Set(constants, value);
                    var point = RatingsTransform.Measure(data, ratedWith, constants, reference);
                    sweep.Points.Add(new SweepPoint
                    {
                        Value = value,
                        Target = knob.Target(point.Balance),
                        RankCorrelationTop1000 = point.Summary.RankCorrelationTop1000,
                        StarOrderBreaks = point.Summary.ProgressionInversions,
                        Top100Pp = point.Summary.Top100Pp,
                    });
                }

                sweep.Suggested = ZeroCrossing(sweep.Points, out bool atEdge);
                sweep.AtEdge = atEdge;
                sweep.Kept = KeepReason(sweep.Points, knob.Get(best));
                if (sweep.Kept != null)
                {
                    sweep.Suggested = knob.Get(best);
                    sweep.AtEdge = false;
                }
                knob.Set(best, sweep.Suggested);
                result.Sweeps.Add(sweep);
                Console.WriteLine(FormattableString.Invariant(
                    $"Balance tuning: round {round}, {knob.Name} -> {sweep.Suggested:0.#####}{(sweep.AtEdge ? " (at the edge of the range tried)" : "")}{(sweep.Kept != null ? $" (kept: {sweep.Kept})" : "")} ({timer.Elapsed:mm\\:ss})"));
            }
        }

        result.SuggestedConstants = best;
        result.Suggested = RatingsTransform.Measure(data, ratedWith, best, reference);
        Console.WriteLine($"Balance tuning: suggested {best}: {BalanceMetrics.Describe(result.Suggested.Balance)}");
        Console.WriteLine($"Balance tuning: suggested: {BalanceMetrics.Describe(result.Suggested.Shortfall)}");

        var path = Path.Combine(webRootPath, FileName);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(result, JsonOptions));
        Console.WriteLine($"Balance tuning saved to {path} ({timer.Elapsed:hh\\:mm\\:ss})");
    }

    public static readonly JsonSerializerOptions JsonOptions = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    // The last run's result, null when there's none
    public static BalanceTuningResult? LoadResult(string webRootPath)
    {
        var path = Path.Combine(webRootPath, FileName);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<BalanceTuningResult>(File.ReadAllText(path), JsonOptions);
    }

    private sealed class Knob
    {
        public string Name = "";
        public string TargetLabel = "";
        public Func<RatingConstants, double> Get = _ => 0;
        public Action<RatingConstants, double> Set = (_, _) => { };
        public Func<BalanceStats, double> Target = _ => 0;
        public Func<double, int, double[]> Grid = (_, _) => Array.Empty<double>();
    }

    private static double[] Relative(double center, int round, double step) =>
        Enumerable.Range(-3, 7).Select(i => center * (1 + i * step / round)).ToArray();

    private static readonly Knob[] Knobs =
    {
        new Knob
        {
            Name = nameof(RatingConstants.PassCalibration),
            TargetLabel = "Worth change per +10% pass pp share",
            Get = c => c.PassCalibration, Set = (c, v) => c.PassCalibration = v,
            Target = b => b.PassShareSlope,
            Grid = (center, round) => Relative(center, round, 0.05),
        },
        new Knob
        {
            Name = nameof(RatingConstants.TechWeight),
            TargetLabel = "Worth change per +10% tech pp share (average of rank bands)",
            Get = c => c.TechWeight, Set = (c, v) => c.TechWeight = v,
            Target = b => TechByRank ? b.TechShareSlopeRanked : b.TechShareSlope,
            Grid = (center, round) => Relative(center, round, 0.1),
        },
        new Knob
        {
            Name = nameof(RatingConstants.OneSaberNerf),
            TargetLabel = "OneSaber maps' worth minus Standard maps' of the same stars",
            Get = c => c.OneSaberNerf, Set = (c, v) => c.OneSaberNerf = v,
            Target = b => b.OneSaberGap,
            Grid = (center, round) => Enumerable.Range(-3, 7).Select(i => Math.Clamp(center + i * 0.1 / round, 0, 0.95)).Distinct().ToArray(),
        },
        new Knob
        {
            Name = nameof(RatingConstants.AccOffset),
            TargetLabel = "Worth of the 20% easiest-acc maps minus the 20% hardest",
            Get = c => c.AccOffset, Set = (c, v) => c.AccOffset = v,
            Target = b => b.PredictedAccGap,
            Grid = (center, round) => Enumerable.Range(-3, 7).Select(i => center + i * 0.0011 / round).ToArray(),
        },
        new Knob
        {
            Name = nameof(RatingConstants.EbpmSlope),
            TargetLabel = "Worth of maps of 400+ peak ebpm minus other maps of the same stars",
            Get = c => c.EbpmSlope, Set = (c, v) => c.EbpmSlope = v,
            Target = b => b.HighEbpmGap,
            Grid = (center, round) => Enumerable.Range(-3, 7).Select(i => Math.Max(0, center + i * 0.003 / round)).Distinct().ToArray(),
        },
    };

    // Why the constant should stay where it is, null when it should move
    private static string? KeepReason(List<SweepPoint> points, double current)
    {
        var finite = points.Where(p => double.IsFinite(p.Target)).ToList();
        if (finite.Count == 0) return null;
        var atCurrent = finite.OrderBy(p => Math.Abs(p.Value - current)).First();
        if (Math.Abs(atCurrent.Target) <= TargetTolerance)
            return $"within tolerance, {BalanceMetrics.Signed(atCurrent.Target)}";
        double response = finite.Max(p => p.Target) - finite.Min(p => p.Target);
        if (response < MinResponse)
            return FormattableString.Invariant($"barely reacts, {response:0.000} over the range tried");
        return null;
    }

    // Value where the target crosses 0, by linear interpolation between the two points around it. Without a crossing,
    // the point closest to 0 (atEdge = true when that's the first or last value tried).
    private static double ZeroCrossing(List<SweepPoint> points, out bool atEdge)
    {
        atEdge = false;
        var ordered = points.Where(p => double.IsFinite(p.Target)).OrderBy(p => p.Value).ToList();
        if (ordered.Count == 0) return points.Count > 0 ? points[points.Count / 2].Value : 0;
        int closest = Enumerable.Range(0, ordered.Count).OrderBy(i => Math.Abs(ordered[i].Target)).First();
        foreach (int i in new[] { closest - 1, closest })
        {
            if (i < 0 || i + 1 >= ordered.Count) continue;
            var a = ordered[i];
            var b = ordered[i + 1];
            if (Math.Sign(a.Target) != Math.Sign(b.Target) && a.Target != b.Target)
            {
                return a.Value + (0 - a.Target) * (b.Value - a.Value) / (b.Target - a.Target);
            }
        }
        atEdge = closest == 0 || closest == ordered.Count - 1;
        return ordered[closest].Value;
    }
}
