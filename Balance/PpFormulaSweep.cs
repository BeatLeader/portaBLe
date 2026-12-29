using RatingAPI.Pp;
using System.Diagnostics;
using System.Text.Json;

namespace portaBLe.Balance;

// Tries each part of the pp formula on its own (the others at their current value), with the ratings as they are, in memory. No
// suggestion: these shape how pp grows with difficulty, which is a design choice. Shown on the Balance Tuning page.
public static class PpFormulaSweep
{
    public const string FileName = "pp-formula.json";

    public static async Task Run(AppContext dbContext, string webRootPath)
    {
        var ratedWith = BalanceTuner.RatedWith;
        var original = PpFormula.Current;
        var timer = Stopwatch.StartNew();
        Console.WriteLine($"pp formula: loading scores (formula {original})...");
        var data = await ScoreSet.Load(dbContext);
        var reference = RatingsTransform.Reference(data, ratedWith);

        var result = new PpFormulaResult
        {
            GeneratedAt = DateTime.UtcNow,
            Formula = original.ToString(),
            RatedWith = ratedWith.Clone(),
            Current = RatingsTransform.Measure(data, ratedWith, ratedWith, reference),
        };

        try
        {
            foreach (var knob in Knobs)
            {
                var sweep = new FormulaSweep { Knob = knob.Name, Explanation = knob.Explanation, CurrentValue = knob.Get(original) };
                foreach (var value in knob.Values)
                {
                    if (Math.Abs(value - sweep.CurrentValue) < 1e-9)
                    {
                        sweep.Points.Add(new FormulaPoint { Value = value, Point = result.Current });
                        continue;
                    }
                    var formula = original.Clone();
                    knob.Set(formula, value);
                    PpFormula.Current = formula;
                    sweep.Points.Add(new FormulaPoint { Value = value, Point = RatingsTransform.Measure(data, ratedWith, ratedWith, reference) });
                    PpFormula.Current = original;
                }
                result.Sweeps.Add(sweep);
                Console.WriteLine($"pp formula: {knob.Name} done ({timer.Elapsed:mm\\:ss})");
            }
        }
        finally
        {
            PpFormula.Current = original;
        }

        var path = Path.Combine(webRootPath, FileName);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(result, BalanceTuner.JsonOptions));
        Console.WriteLine($"pp formula sweeps saved to {path} ({timer.Elapsed:hh\\:mm\\:ss})");
    }

    // The last run's result, null when there's none
    public static PpFormulaResult? LoadResult(string webRootPath)
    {
        var path = Path.Combine(webRootPath, FileName);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<PpFormulaResult>(File.ReadAllText(path), BalanceTuner.JsonOptions);
    }

    private sealed class Knob
    {
        public string Name = "";
        public string Explanation = "";
        public Func<PpFormula, double> Get = _ => 0;
        public Action<PpFormula, double> Set = (_, _) => { };
        public double[] Values = Array.Empty<double>();
    }

    // Only the parts of the formula that shape how pp grows. AccWeight duplicates AccRating.Scale and TechWeight is balanced by
    // BalanceTuner, so neither is here.
    private static readonly Knob[] Knobs =
    {
        new Knob
        {
            Name = nameof(PpFormula.PassExponent),
            Explanation = "Pass pp grows with e^(pass^(1/x)). Lower x = pass pp climbs faster on high pass ratings.",
            Get = f => f.PassExponent, Set = (f, v) => f.PassExponent = v,
            Values = new[] { 2.2, 2.4, 2.5, 2.62, 2.75, 2.9, 3.1 },
        },
        new Knob
        {
            Name = nameof(PpFormula.PassOffset),
            Explanation = "Subtracted from pass pp. Higher = easy maps get less pass pp (the cut matters most where pass pp is small).",
            Get = f => f.PassOffset, Set = (f, v) => f.PassOffset = v,
            Values = new[] { 10.0, 20, 25, 30, 35, 40, 50 },
        },
    };
}
