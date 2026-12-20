using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using RatingAPI.AccAi;
using System.Globalization;
using System.Text;

namespace portaBLe.Research;

// How well each database's Acc AI predicts the accuracy players get, to compare Acc AI models. The target is the Acc AI's
// training target: what a map's top 50 plays get (nomod), on the maps well played enough for that to mean something.
//
// Errors are in log(1 - acc), the lost accuracy: a 0.05% miss at 99.5% is 10% of the lost acc, the same as a 0.5% miss at
// 95%. Linear acc errors make the high acc maps look like noise; this is the metric the Acc AI is trained and checked with.
// Each model gets one offset over all the maps (its predicted acc is a best run, not the average of a top 50), so a kind of
// map's bias is how much it's over or underweighted compared to the others. Every map counts once.
//
// The averages over all maps hide what changes: a new model that fixes acc and extreme maps and leaves the rest alone has
// the same mean. The report is by kind of map, with a paired bootstrap of each model against the first one for each of them.
public static class AccAiEvaluation
{
    public const string CsvFile = "accai-eval.csv";
    private const string NoFarm = "@nofarm";

    // The Acc AI's training target: the average of a map's top 50 replays
    private const int TopScores = 50;
    // Scores under this accuracy are left out of the player skill fit: barely passed, they say more about the player
    private const float MinAcc = 0.8f;
    private const int MinPlayerScores = 30;
    private const int MinItemScores = 10;
    private const int Iterations = 60;
    // Underperformed maps: the players of their top 50 are this share of the maps' weakest (their top 50 is lower than the
    // map deserves: the best players haven't played it)
    private const double UnderperformedShare = 0.10;
    private const int Resamples = 1000;

    // Modifiers that hardly change the accuracy. Scores with any other or with a speed modifier are left out.
    private static readonly HashSet<string> Harmless = new() { "NO", "NB" };

    private record ScoreRow(string PlayerId, string LeaderboardId, float Accuracy, string? Modifiers);
    private record MapInfo(string Id, string Name, string Difficulty, string Mode, string? Type, float Pass, int Notes, float Multi);
    // Predicted: the stored predicted acc, a best run after Farmability. Run: the model's own, Farmability undone.
    private record Model(string Name, Dictionary<string, double> Predicted, Dictionary<string, double> Run, Dictionary<string, double> LogReweight);

    // A map of the evaluation: the average acc of its top 50, and how strong its top 50's players are
    private record Target(string Id, double Acc, double Strength);

    public static async Task Run(string webRoot, IReadOnlyList<string> databases)
    {
        Console.WriteLine($"Reading the scores of {Path.GetFileName(databases[0])}");
        List<ScoreRow> scores;
        Dictionary<string, MapInfo> maps;
        using (var db = await Databases.OpenReadOnlyAsync(databases[0]))
        {
            scores = await db.Scores.AsNoTracking()
                .Select(s => new ScoreRow(s.PlayerId, s.LeaderboardId, s.Accuracy, s.Modifiers)).ToListAsync();
            maps = (await db.Leaderboards.AsNoTracking()
                .Select(l => new { l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount, l.MultiPercentage }).ToListAsync())
                .ToDictionary(l => l.Id, l => new MapInfo(l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount, l.MultiPercentage));
        }

        var models = new List<Model>();
        foreach (var given in databases)
        {
            // file.db@nofarm: rated with Farmability.Enabled=false, its predicted acc is already the model's own
            bool farmed = !given.EndsWith(NoFarm);
            string path = farmed ? given : given[..^NoFarm.Length];
            using var db = await Databases.OpenReadOnlyAsync(path);
            int count = await db.Scores.CountAsync();
            if (count != scores.Count)
            {
                Console.WriteLine($"Warning: {Path.GetFileName(path)} has {count} scores, {Path.GetFileName(databases[0])} {scores.Count}: not the same scores");
            }
            var leaderboards = await db.Leaderboards.AsNoTracking()
                .Select(l => new { l.Id, l.PredictedAcc, l.AccReweight, l.NoteCount, l.NoteSpan }).ToListAsync();
            var predicted = leaderboards.Where(l => l.PredictedAcc > 0 && l.NoteCount > 0).ToList();
            models.Add(new Model(Path.GetFileNameWithoutExtension(path) + (farmed ? "" : " nofarm"),
                predicted.ToDictionary(l => l.Id, l => (double)l.PredictedAcc),
                // As AccPredictor.Predict: seconds per attempt = the notes' span + 4 + 2
                predicted.ToDictionary(l => l.Id, l => farmed ? Farmability.RunAcc(l.PredictedAcc, l.NoteCount, l.NoteSpan + 6.0) : l.PredictedAcc),
                leaderboards.Where(l => l.AccReweight > 0).ToDictionary(l => l.Id, l => Math.Log(l.AccReweight))));
        }

        var nomod = scores.Where(s => IsNomod(s.Modifiers) && s.Accuracy > 0 && s.Accuracy <= 1).ToList();
        var skills = PlayerSkills(nomod);
        var (targets, tooFew, underperformed) = Targets(nomod, skills, maps);
        Console.WriteLine($"{targets.Count} maps with {TopScores} nomod scores ({tooFew} with fewer left out, {underperformed} underperformed left out)");

        var report = new StringBuilder();
        report.AppendLine($"Nomod: the average acc of each map's top {TopScores} (best score per player). Left out: {tooFew} maps with fewer than "
            + $"{TopScores} players, {underperformed} underperformed (their top {TopScores}'s players the weakest {UnderperformedShare:P0}).");
        report.AppendLine("Error = ln(1 - predicted) - ln(1 - top 50), x100: % of the lost acc. Less each model's offset over all the maps.");
        report.AppendLine("Bias > 0: the model expects more lost acc than players have (acc overweighted), < 0: less (underweighted).");
        Report(report, "As rated: the stored predicted acc, with Farmability (what the stars use)", targets, maps, models, m => m.Predicted);
        Report(report, "The model only: Farmability undone (what the Acc AI is trained on)", targets, maps, models, m => m.Run);
        ReportReweight(report, targets, maps, models);
        Console.Write(report.ToString());

        var csv = Path.Combine(webRoot, CsvFile);
        await File.WriteAllTextAsync(csv, Csv(targets, maps, models));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "accai-eval.txt"), report.ToString());
        Console.WriteLine($"Saved {csv} and accai-eval.txt");
    }

    private static bool IsNomod(string? modifiers) => string.IsNullOrEmpty(modifiers)
        || modifiers.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries).All(Harmless.Contains);

    // ---- Targets --------------------------------------------------------------------------------------------------------

    // Each player's acc skill: acc = skill + map difficulty, least squares by alternating means, on the scores above MinAcc of
    // the players with MinPlayerScores of them. Only to tell which maps' top 50 is made of weaker players.
    private static Dictionary<string, double> PlayerSkills(List<ScoreRow> scores)
    {
        var kept = scores.Where(s => s.Accuracy >= MinAcc).ToList();
        for (int round = 0; round < 2; round++)
        {
            var players = kept.GroupBy(s => s.PlayerId).Where(g => g.Count() >= MinPlayerScores).Select(g => g.Key).ToHashSet();
            kept = kept.Where(s => players.Contains(s.PlayerId)).ToList();
            var items = kept.GroupBy(s => s.LeaderboardId).Where(g => g.Count() >= MinItemScores).Select(g => g.Key).ToHashSet();
            kept = kept.Where(s => items.Contains(s.LeaderboardId)).ToList();
        }
        var skill = kept.Select(s => s.PlayerId).Distinct().ToDictionary(p => p, _ => 0.0);
        var difficulty = kept.Select(s => s.LeaderboardId).Distinct().ToDictionary(m => m, _ => 0.0);
        var byMap = kept.GroupBy(s => s.LeaderboardId).ToList();
        var byPlayer = kept.GroupBy(s => s.PlayerId).ToList();
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            foreach (var g in byMap) difficulty[g.Key] = g.Average(s => s.Accuracy - skill[s.PlayerId]);
            foreach (var g in byPlayer) skill[g.Key] = g.Average(s => s.Accuracy - difficulty[s.LeaderboardId]);
        }
        return skill;
    }

    private static (List<Target> Targets, int TooFew, int Underperformed) Targets(List<ScoreRow> scores,
        Dictionary<string, double> skills, Dictionary<string, MapInfo> maps)
    {
        var all = new List<Target>();
        int tooFew = 0;
        foreach (var g in scores.GroupBy(s => s.LeaderboardId))
        {
            if (!maps.ContainsKey(g.Key)) continue;
            // A player's best score on the map
            var top = g.GroupBy(s => s.PlayerId).Select(p => p.MaxBy(s => s.Accuracy)!).OrderByDescending(s => s.Accuracy).Take(TopScores).ToList();
            if (top.Count < TopScores)
            {
                tooFew++;
                continue;
            }
            var known = top.Where(s => skills.ContainsKey(s.PlayerId)).Select(s => skills[s.PlayerId]).ToList();
            all.Add(new Target(g.Key, top.Average(s => (double)s.Accuracy), known.Count > 0 ? known.Average() : double.NegativeInfinity));
        }
        var strengths = all.Select(t => t.Strength).Order().ToList();
        double threshold = strengths[(int)(strengths.Count * UnderperformedShare)];
        var kept = all.Where(t => t.Strength >= threshold).ToList();
        return (kept, tooFew, all.Count - kept.Count);
    }

    // ---- Report ---------------------------------------------------------------------------------------------------------

    private static double LogLost(double acc) => Math.Log(Math.Max(1e-6, 1 - acc));

    // The kinds of maps the report is by
    private static List<(string Label, Func<MapInfo, Target, bool> Filter)> Slices() => new()
    {
        ("all", (_, _) => true),
        ("true acc >= 99%", (_, t) => t.Acc >= 0.99),
        ("true acc 98-99%", (_, t) => t.Acc is >= 0.98 and < 0.99),
        ("true acc 96.5-98%", (_, t) => t.Acc is >= 0.965 and < 0.98),
        ("true acc < 96.5% (extreme)", (_, t) => t.Acc < 0.965),
        ("type acc", (m, _) => m.Type == "acc"),
        ("type tech", (m, _) => m.Type == "tech"),
        ("type midspeed", (m, _) => m.Type == "midspeed"),
        ("type speed", (m, _) => m.Type == "speed"),
        ("type extreme", (m, _) => m.Type == "extreme"),
        // MultiPercentage: the share of swings with several notes. 0.18 of the swings ~ 30% of the notes in doubles, 0.33 ~ 50%
        ("doubles >= 30% of notes", (m, _) => m.Multi >= 0.18),
        ("doubles >= 50% of notes", (m, _) => m.Multi >= 0.33),
        ("notes < 150", (m, _) => m.Notes < 150),
        ("notes < 300", (m, _) => m.Notes < 300),
        ("notes 300-800", (m, _) => m.Notes is >= 300 and < 800),
        ("notes 800-1500", (m, _) => m.Notes is >= 800 and < 1500),
        ("notes >= 1500", (m, _) => m.Notes >= 1500),
        ("acc >= 99% and notes < 300", (m, t) => t.Acc >= 0.99 && m.Notes < 300),
    };

    private static void Report(StringBuilder report, string title, List<Target> targets, Dictionary<string, MapInfo> maps, List<Model> models,
        Func<Model, Dictionary<string, double>> predictions)
    {
        var predicted = models.Select(predictions).ToList();
        // The maps every model predicts
        var used = targets.Where(t => predicted.All(p => p.ContainsKey(t.Id))).ToList();
        // Each model's error of each map, ln(1 - predicted) - ln(1 - top 50), less the model's offset over all the maps
        var raw = predicted.Select(p => used.Select(t => LogLost(p[t.Id]) - LogLost(t.Acc)).ToArray()).ToArray();
        var offsets = raw.Select(e => e.Average()).ToArray();
        var errors = raw.Select((e, m) => e.Select(x => x - offsets[m]).ToArray()).ToArray();

        report.AppendLine();
        report.AppendLine($"==== {title}, {used.Count} maps");
        Row(report, "", models.Select(m => m.Name));
        Row(report, "  offset (predicted best run vs top 50)", offsets.Select(o => Signed(o * 100)));
        Row(report, "  slope ln lost top 50 / ln lost predicted", predicted.Select(p => Format(Slope(used.Select(t => LogLost(p[t.Id])).ToArray(), used.Select(t => LogLost(t.Acc)).ToArray()), "0.000")));
        Row(report, "  Spearman", predicted.Select(p => Format(Spearman(used.Select(t => p[t.Id]).ToArray(), used.Select(t => t.Acc).ToArray()), "0.0000")));
        report.AppendLine();
        report.AppendLine($"By kind of map: RMSE / bias, then each model's RMSE - {models[0].Name}'s, mean [95%] on the same resampled maps (paired).");
        report.AppendLine("An interval without 0 is a real difference. Negative = better than the first.");
        Row(report, "", models.Select(m => m.Name).Concat(models.Skip(1).Select(m => "vs first: " + m.Name)), 44);

        var random = new Random(1);
        foreach (var (label, filter) in Slices())
        {
            var index = Enumerable.Range(0, used.Count).Where(i => filter(maps[used[i].Id], used[i])).ToArray();
            if (index.Length < 5) continue;
            var cells = errors.Select(e => $"{Format(Rms(index.Select(i => e[i])) * 100, "0.00")} / {Signed(index.Average(i => e[i]) * 100)}").ToList();
            for (int m = 1; m < models.Count; m++)
            {
                var differences = new double[Resamples];
                var sample = new int[index.Length];
                for (int r = 0; r < Resamples; r++)
                {
                    for (int k = 0; k < sample.Length; k++) sample[k] = index[random.Next(index.Length)];
                    differences[r] = (Rms(sample.Select(i => errors[m][i])) - Rms(sample.Select(i => errors[0][i]))) * 100;
                }
                Array.Sort(differences);
                cells.Add($"{Signed(differences.Average())} [{Signed(differences[(int)(Resamples * 0.025)])}, {Signed(differences[(int)(Resamples * 0.975) - 1])}]");
            }
            Row(report, $"  {label} ({index.Length})", cells, 44);
        }
    }

    // The acc reweighter's multipliers by kind of map: what it had to correct. > 0: it raised the maps' acc rating (the Acc
    // AI underweighted them). Its average over all the maps says little: most maps stay about the same.
    private static void ReportReweight(StringBuilder report, List<Target> targets, Dictionary<string, MapInfo> maps, List<Model> models)
    {
        var reweighted = models.Where(m => m.LogReweight.Count > 0).ToList();
        report.AppendLine();
        if (reweighted.Count == 0)
        {
            report.AppendLine("==== No acc reweighter multipliers in these databases");
            return;
        }
        report.AppendLine("==== Acc reweighter multipliers by kind of map, mean ln multiplier / mean |ln multiplier|, x100. > 0: it raised them (underweighted by the Acc AI).");
        Row(report, "", reweighted.Select(m => m.Name));
        var used = targets.Where(t => reweighted.All(m => m.LogReweight.ContainsKey(t.Id))).ToList();
        foreach (var (label, filter) in Slices())
        {
            var slice = used.Where(t => filter(maps[t.Id], t)).ToList();
            if (slice.Count < 5) continue;
            Row(report, $"  {label} ({slice.Count})", reweighted.Select(m =>
                $"{Signed(slice.Average(t => m.LogReweight[t.Id]) * 100)} / {Format(slice.Average(t => Math.Abs(m.LogReweight[t.Id])) * 100, "0.00")}"));
        }
    }

    private static void Row(StringBuilder report, string label, IEnumerable<string> cells, int width = 30) =>
        report.AppendLine(label.PadRight(44) + string.Concat(cells.Select(c => c.PadLeft(width))));

    private static string Format(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Signed(double value) => Format(Math.Round(value, 2) + 0.0, "+0.00;-0.00;+0.00");

    // ---- Statistics -----------------------------------------------------------------------------------------------------

    private static double Rms(IEnumerable<double> values) => Math.Sqrt(values.Average(v => v * v));

    // Least squares slope of y on x
    private static double Slope(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        return x.Zip(y, (a, b) => (a - mx) * (b - my)).Sum() / x.Sum(a => (a - mx) * (a - mx));
    }

    private static double Pearson(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        double sxy = x.Zip(y, (a, b) => (a - mx) * (b - my)).Sum();
        return sxy / Math.Sqrt(x.Sum(a => (a - mx) * (a - mx)) * y.Sum(b => (b - my) * (b - my)));
    }

    private static double Spearman(double[] x, double[] y) => Pearson(Ranks(x), Ranks(y));

    // Ranks from 1, ties given their average rank
    private static double[] Ranks(double[] values)
    {
        var order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
        var ranks = new double[values.Length];
        for (int start = 0; start < order.Length;)
        {
            int end = start;
            while (end + 1 < order.Length && values[order[end + 1]] == values[order[start]]) end++;
            for (int k = start; k <= end; k++) ranks[order[k]] = (start + end) / 2.0 + 1;
            start = end + 1;
        }
        return ranks;
    }

    // ---- Per map --------------------------------------------------------------------------------------------------------

    private static string Csv(List<Target> targets, Dictionary<string, MapInfo> maps, List<Model> models)
    {
        var csv = new StringBuilder();
        csv.AppendLine($"id,name,difficulty,mode,type,pass,notes,multi_swing_share,top{TopScores}_acc,top{TopScores}_strength"
            + string.Concat(models.Select(m => $",predicted_{m.Name}")) + string.Concat(models.Select(m => $",run_{m.Name}")) + string.Concat(models.Select(m => $",reweight_{m.Name}")));
        string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        string Number(double value) => double.IsNaN(value) ? "" : value.ToString("0.#####", CultureInfo.InvariantCulture);
        foreach (var t in targets)
        {
            var map = maps[t.Id];
            csv.Append($"{t.Id},{Quote(map.Name)},{map.Difficulty},{map.Mode},{map.Type},{Number(map.Pass)},{map.Notes},{Number(map.Multi)},{Number(t.Acc)},{Number(t.Strength)}");
            foreach (var model in models) csv.Append(',').Append(model.Predicted.TryGetValue(t.Id, out double p) ? Number(p) : "");
            foreach (var model in models) csv.Append(',').Append(model.Run.TryGetValue(t.Id, out double r) ? Number(r) : "");
            foreach (var model in models) csv.Append(',').Append(model.LogReweight.TryGetValue(t.Id, out double r) ? Number(Math.Exp(r)) : "");
            csv.AppendLine();
        }
        return csv.ToString();
    }
}
