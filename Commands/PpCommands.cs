using Microsoft.EntityFrameworkCore;
using portaBLe.Refresh;
using RatingAPI.Pp;
using RatingAPI.Ratings;
using System.Globalization;
using static System.FormattableString;

namespace portaBLe.Commands;

public static class PpCommands
{
    private static readonly float[] DefaultAccuracies = { 1f, 0.995f, 0.99f };
    private static readonly string[] SpeedModifierNames = { "none", "FS", "SFS", "BFS", "BSF" };

    private static readonly Argument CsvFile = Argument.Value("out.csv", "The .csv file to write") with { Required = true };

    public static readonly Command[] All =
    {
        new("pp", new[]
        {
            Argument.Database,
            Argument.Value("leaderboard id") with { Required = true },
            Argument.Value("acc", "From 0 to 1") with { Default = "1" },
            Argument.Value("modifiers", "FS, SF..."),
        }, "What a score pays", PrintPp),
        new("ppat", new[]
        {
            Argument.Database,
            CsvFile,
            Argument.Value("acc", "From 0 to 1. 1, 0.995 and 0.99 by default") with { Many = true },
            Argument.Flag("parts", "The acc pp too, without modifiers"),
        }, "What scores at these accuracies pay on every leaderboard (parts: the acc pp too, without modifiers)", ExportPpAt),
        new("ppshape", new[] { Argument.Database }, "Where the mid star top bonus bends the maps' pp curves", PrintPpShape),
        new("speedstars", new[] { Argument.Database, CsvFile }, "Every leaderboard's stars with each speed modifier, rated again", ExportSpeedStars),
        new("slidershare", new[] { Argument.Database, CsvFile }, "Every leaderboard's share of sliders", ExportSliderShares),
    };

    private static async Task PrintPp(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        var id = args.At(0) ?? throw new ArgumentException("Which leaderboard?");
        float accuracy = args.At(1) is string given ? float.Parse(given, CultureInfo.InvariantCulture) : 1f;
        string modifiers = args.At(2) ?? "";

        var lb = await db.Leaderboards.Include(l => l.ModifiersRating).FirstAsync(l => l.Id == id);
        var pp = RatingMath.PpOf(accuracy, modifiers, lb);
        Console.WriteLine(Invariant($"{lb.Name} {lb.DifficultyName} ({lb.Stars:0.00} stars) at {accuracy * 100:0.##}% {modifiers}"));
        Console.WriteLine(Invariant($"{pp.Pp:0.0}pp: pass {pp.Pass:0.0}, acc {pp.Acc:0.0}, tech {pp.Tech:0.0}, modifiers {pp.Bonus:+0.0;-0.0;0}"));
    }

    private static async Task ExportPpAt(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        bool parts = args.Has("parts");
        var accuracies = args.Numbers() is { Length: > 0 } given ? given : DefaultAccuracies;

        var header = "id,name,mode,notes,modifier,stars" + string.Concat(accuracies.Select(a => Invariant($",pp{a * 100:0.##}")));
        if (parts) header += string.Concat(accuracies.Select(a => Invariant($",acc{a * 100:0.##}")));
        var lines = new List<string> { header };

        foreach (var lb in await db.Leaderboards.Include(l => l.ModifiersRating).Where(l => l.Stars > 0).ToListAsync())
        {
            void AddRow(string modifier, float stars)
            {
                var scores = accuracies.Select(a => RatingMath.PpOf(a, modifier, lb)).ToList();
                var row = Invariant($"{lb.Id},\"{lb.Name.Replace("\"", "'")} {lb.DifficultyName}\",{lb.ModeName},{lb.NoteCount},{(modifier == "" ? "none" : modifier)},{stars:0.###}")
                    + string.Concat(scores.Select(s => Invariant($",{s.Pp:0.##}")));
                if (parts) row += string.Concat(scores.Select(s => Invariant($",{s.Acc:0.##}")));
                lines.Add(row);
            }

            AddRow("", lb.Stars);
            if (parts || lb.ModifiersRating is not { } modifiers) continue;
            AddRow("SS", modifiers.SSStars);
            AddRow("FS", modifiers.FSStars);
            AddRow("SF", modifiers.SFStars);
        }
        await Write(args, lines);
    }

    // Compares the pp from 90 to 100% with and without PpFormula.MidStarTopBonus
    private static async Task PrintPpShape(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        var leaderboards = await db.Leaderboards.Where(l => l.Stars > 0).ToListAsync();
        float[][] PpCurves() => leaderboards
            .Select(lb => Enumerable.Range(0, 201).Select(i => RatingMath.PpOf((float)(0.9 + i * 0.0005), "", lb).Pp).ToArray()).ToArray();

        var with = PpCurves();
        PpFormula.Current.MidStarTopBonus = 0;
        var without = PpCurves();

        var changed = Enumerable.Range(0, leaderboards.Count).Where(i => !with[i].SequenceEqual(without[i]))
            .Select(i => (Map: leaderboards[i], Drop: WorstSlopeDrop(with[i]), DropWithout: WorstSlopeDrop(without[i]), Falls: Falls(with[i])))
            .OrderByDescending(m => m.Drop - m.DropWithout).ToList();
        Console.WriteLine($"{changed.Count} maps have the bonus. Pp falls somewhere on {changed.Count(m => m.Falls)}. " +
                          $"The slope drops by over 1 point more than without it on {changed.Count(m => m.Drop > m.DropWithout + 0.01)}.");
        foreach (var m in changed.Take(10))
            Console.WriteLine(Invariant($"  {m.Map.Name} {m.Map.DifficultyName} ({m.Map.Stars:0.00}*, predicted {m.Map.PredictedAcc * 100:0.00}%): {m.Drop * 100:0.0}% drop, {m.DropWithout * 100:0.0}% without it"));
    }

    private static bool Falls(float[] pp) => Enumerable.Range(1, pp.Length - 1).Any(i => pp[i] < pp[i - 1]);

    // The largest drop of the slope from one step to the next, relative to the slope before it
    private static double WorstSlopeDrop(float[] pp)
    {
        double worst = 0;
        for (int i = 2; i < pp.Length; i++)
        {
            double before = pp[i - 1] - pp[i - 2], after = pp[i] - pp[i - 1];
            if (before > 0.05) worst = Math.Max(worst, (before - after) / before);
        }
        return worst;
    }

    private static async Task ExportSpeedStars(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        var header = "id" + string.Concat(SpeedModifierNames.Select(name => $",{name}Stars,{name}PredictedAcc"));
        var rows = MapFiles.ReadAll(await RatingsRefresh.MapKeys(db), map =>
        {
            var ratings = MapRater.Rate(map, SpeedModifierNames);
            return string.Concat(SpeedModifierNames.Select(name => Invariant($",{ratings[name].Stars:0.####},{ratings[name].PredictedAcc:0.#####}")));
        });
        await Write(args, rows.Select(row => row.Key + row.Value).Prepend(header));
    }

    private static async Task ExportSliderShares(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        var counts = CurvesRefresh.ReadCounts(await RatingsRefresh.MapKeys(db));
        await Write(args, counts.Select(c => Invariant($"{c.Key},{c.Value.SliderShare},{c.Value.NoteCount}")).Prepend("id,sliders,notes"));
    }

    private static async Task Write(CommandArguments args, IEnumerable<string> lines)
    {
        var path = args.Others.FirstOrDefault(a => a.EndsWith(".csv")) ?? throw new ArgumentException("Which .csv file to write?");
        await File.WriteAllLinesAsync(path, lines);
        Console.WriteLine($"Wrote {path}");
    }
}
