using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using System.Globalization;
using System.Text;

namespace portaBLe.Research;

// How well each database's Acc AI ranks maps against each other, the way the Acc AI models are compared in training:
//
// - Real scores without misses (FC), nomod, from no skill fit: what players really lost on each map.
// - A player's scores of one calendar quarter make a group, with at least MinGroupScores of them (players improve: their
//   scores from another quarter don't say how far off the model usually is for them now).
// - Each score's error is ln(lost) - ln(predicted lost), lost = 1 - acc: the ratio of what the player lost to what the
//   model predicted. Less the average of the player's group: how far off the model usually is for that player.
// - A map's error is the average of its scores', on maps with MinMapScores of them, then the RMS over the maps.
//
// The result is a share of the lost acc (2.5%: a map that costs 2 points is predicted about 1.95 or 2.05). The groups'
// averages take out any error shared by all maps, so it doesn't show a model too high or too low on all maps alike. Even
// a perfect model gets the noise floor: each map only has so many scores (the average's standard error, reported).
//
// The averages over all maps hide what changes: the report is also by kind of map, with a paired bootstrap of each model
// against the first one.
public static class AccAiEvaluation
{
    public const string CsvFile = "accai-eval.csv";

    private const int MinGroupScores = 3;
    private const int MinMapScores = 8;
    // A map's top 50 acc, only to sort maps into the slices by acc
    private const int TopScores = 50;
    // Scores at 99.99% and up are left out: their lost acc is mostly rounding
    private const double MaxAcc = 0.9999;
    private const int Resamples = 1000;

    // Modifiers that hardly change the accuracy (NF, NO, NB: not with a full combo). Scores with any other are left out.
    private static readonly HashSet<string> Harmless = new() { "NF", "NO", "NB", "BE", "IF" };

    private record ScoreRow(string PlayerId, string LeaderboardId, float Accuracy, string? Modifiers, bool FC, int Timepost);
    // Speed: "" for nomod, else SS / FS / SF (the map's id is then id|SS ...)
    private record MapInfo(string Id, string Name, string Difficulty, string Mode, string? Type, float Pass, int Notes, float Multi, string Speed = "");
    private record Model(string Name, Dictionary<string, double> Predicted, Dictionary<string, double> LogReweight);

    // A map of the evaluation. Acc: the average acc of its kept scores, TopAcc: of its top 50 nomod (NaN with fewer players).
    // Errors: each model's map error. Noise: the standard error of a map's average, the same for every model nearly.
    private record Target(string Id, int Scores, double Acc, double TopAcc, double[] Errors, double Noise);

    public static async Task Run(string webRoot, IReadOnlyList<string> databases)
    {
        Console.WriteLine($"Reading the scores of {Path.GetFileName(databases[0])}");
        List<ScoreRow> scores;
        Dictionary<string, MapInfo> maps;
        using (var db = await Databases.OpenReadOnlyAsync(databases[0]))
        {
            scores = await db.Scores.AsNoTracking()
                .Select(s => new ScoreRow(s.PlayerId, s.LeaderboardId, s.Accuracy, s.Modifiers, s.FC, s.Timepost)).ToListAsync();
            maps = (await db.Leaderboards.AsNoTracking()
                .Select(l => new { l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount, l.MultiPercentage }).ToListAsync())
                .ToDictionary(l => l.Id, l => new MapInfo(l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount, l.MultiPercentage));
        }

        var models = new List<Model>();
        foreach (var path in databases)
        {
            using var db = await Databases.OpenReadOnlyAsync(path);
            int count = await db.Scores.CountAsync();
            if (count != scores.Count)
            {
                Console.WriteLine($"Warning: {Path.GetFileName(path)} has {count} scores, {Path.GetFileName(databases[0])} {scores.Count}: not the same scores");
            }
            var leaderboards = await db.Leaderboards.AsNoTracking()
                .Select(l => new { l.Id, l.PredictedAcc, l.AccReweight, l.NoteCount,
                    SS = l.ModifiersRating == null ? 0 : l.ModifiersRating.SSPredictedAcc,
                    FS = l.ModifiersRating == null ? 0 : l.ModifiersRating.FSPredictedAcc,
                    SF = l.ModifiersRating == null ? 0 : l.ModifiersRating.SFPredictedAcc }).ToListAsync();
            var predicted = leaderboards.Where(l => l.NoteCount > 0)
                .SelectMany(l => new (string Key, float Acc)[] { (l.Id, l.PredictedAcc), (l.Id + "|SS", l.SS), (l.Id + "|FS", l.FS), (l.Id + "|SF", l.SF) })
                .Where(p => p.Acc > 0 && p.Acc < 1).ToList();
            models.Add(new Model(Path.GetFileNameWithoutExtension(path),
                predicted.ToDictionary(l => l.Key, l => (double)l.Acc),
                leaderboards.Where(l => l.AccReweight > 0).ToDictionary(l => l.Id, l => Math.Log(l.AccReweight))));
        }

        var nomod = scores.Where(s => IsNomod(s.Modifiers) && s.Accuracy > 0 && s.Accuracy <= 1).ToList();
        var topAcc = TopAccs(nomod);
        var (targets, kept, groups) = Targets(nomod, maps, models, topAcc);
        Console.WriteLine($"{kept} scores without misses in {groups} player quarters, {targets.Count} maps with {MinMapScores} of them");

        var report = new StringBuilder();
        report.AppendLine($"Nomod scores without misses, under {MaxAcc:P2}: {kept} in {groups} groups of a player's scores in a calendar quarter "
            + $"(at least {MinGroupScores}), on {targets.Count} maps with at least {MinMapScores} of them.");
        report.AppendLine("Score error = ln(lost acc) - ln(predicted lost acc), less its group's average. Map error = its scores' average. x100: % of the lost acc.");
        report.AppendLine("Bias > 0: the model expects more lost acc than players have, compared to the other maps (acc overweighted), < 0: less.");
        report.AppendLine("Noise: what a perfect model would still get, from each map's number of scores. Above noise = sqrt(RMSE^2 - noise^2).");
        Report(report, targets, maps, models, Slices());
        ReportReweight(report, targets, maps, models);

        // With the speed modifiers: their scores against the modifier's own predicted acc, in the same player quarters as the
        // nomod ones. The bias says whether the model gets the acc a modifier costs right, against nomod.
        foreach (var info in maps.Values.ToList())
            foreach (var speed in Speeds) maps[info.Id + "|" + speed] = info with { Id = info.Id + "|" + speed, Speed = speed };
        var withSpeed = nomod.Concat(scores.Where(s => s.Accuracy > 0 && s.Accuracy <= 1 && SpeedOf(s.Modifiers) is { } speed)
            .Select(s => s with { LeaderboardId = s.LeaderboardId + "|" + SpeedOf(s.Modifiers) })).ToList();
        var (speedTargets, speedKept, speedGroups) = Targets(withSpeed, maps, models, topAcc);
        report.AppendLine();
        report.AppendLine($"======== With SS / FS / SF scores (each against the modifier's predicted acc): {speedKept} scores in {speedGroups} groups");
        Report(report, speedTargets, maps, models, SpeedSlices());
        Console.Write(report.ToString());

        var csv = Path.Combine(webRoot, CsvFile);
        await File.WriteAllTextAsync(csv, Csv(targets, maps, models));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "accai-eval.txt"), report.ToString());
        Console.WriteLine($"Saved {csv} and accai-eval.txt");
    }

    private static readonly string[] Speeds = { "SS", "FS", "SF" };

    // The speed modifier of a score with one, and otherwise only harmless ones (null: none, or others)
    private static string? SpeedOf(string? modifiers)
    {
        if (string.IsNullOrEmpty(modifiers)) return null;
        var parts = modifiers.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries);
        var speeds = parts.Where(Speeds.Contains).ToList();
        return speeds.Count == 1 && parts.All(p => Speeds.Contains(p) || Harmless.Contains(p)) ? speeds[0] : null;
    }

    private static bool IsNomod(string? modifiers) => string.IsNullOrEmpty(modifiers)
        || modifiers.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries).All(Harmless.Contains);

    // The calendar quarter of a score, UTC
    private static int Quarter(int timepost)
    {
        var date = DateTimeOffset.FromUnixTimeSeconds(timepost).UtcDateTime;
        return date.Year * 4 + (date.Month - 1) / 3;
    }

    // ---- Targets --------------------------------------------------------------------------------------------------------

    // The average acc of each map's top 50 nomod scores (best per player), for the slices by acc only
    private static Dictionary<string, double> TopAccs(List<ScoreRow> scores) => scores.GroupBy(s => s.LeaderboardId)
        .Select(g => (g.Key, Top: g.GroupBy(s => s.PlayerId).Select(p => p.Max(s => s.Accuracy)).OrderDescending().Take(TopScores).ToList()))
        .Where(m => m.Top.Count >= TopScores)
        .ToDictionary(m => m.Key, m => m.Top.Average(a => (double)a));

    private static (List<Target> Targets, int Kept, int Groups) Targets(List<ScoreRow> scores, Dictionary<string, MapInfo> maps,
        List<Model> models, Dictionary<string, double> topAcc)
    {
        // Every model sees the same scores: on the maps they all predict
        var usable = scores.Where(s => s.FC && s.Accuracy < MaxAcc && maps.ContainsKey(s.LeaderboardId)
            && models.All(m => m.Predicted.ContainsKey(s.LeaderboardId))).ToList();
        var grouped = usable.GroupBy(s => (s.PlayerId, Quarter(s.Timepost))).Where(g => g.Count() >= MinGroupScores).ToList();

        // Each score's error for each model, less its group's average
        var residuals = new List<(string Map, double Acc, double[] Errors)>();
        foreach (var group in grouped)
        {
            var rows = group.ToList();
            var errors = models.Select(m => rows.Select(s => LogLost(s.Accuracy) - LogLost(m.Predicted[s.LeaderboardId])).ToArray()).ToArray();
            var offsets = errors.Select(e => e.Average()).ToArray();
            for (int i = 0; i < rows.Count; i++)
            {
                residuals.Add((rows[i].LeaderboardId, rows[i].Accuracy, errors.Select((e, m) => e[i] - offsets[m]).ToArray()));
            }
        }

        var targets = new List<Target>();
        foreach (var g in residuals.GroupBy(r => r.Map))
        {
            var rows = g.ToList();
            if (rows.Count < MinMapScores) continue;
            var means = Enumerable.Range(0, models.Count).Select(m => rows.Average(r => r.Errors[m])).ToArray();
            // The standard error of the first model's average: the residuals' spread is the players', nearly the same for every model
            double variance = rows.Sum(r => Math.Pow(r.Errors[0] - means[0], 2)) / (rows.Count - 1);
            targets.Add(new Target(g.Key, rows.Count, rows.Average(r => r.Acc), topAcc.GetValueOrDefault(g.Key.Split('|')[0], double.NaN),
                means, Math.Sqrt(variance / rows.Count)));
        }
        return (targets, grouped.Sum(g => g.Count()), grouped.Count);
    }

    // ---- Report ---------------------------------------------------------------------------------------------------------

    private static double LogLost(double acc) => Math.Log(Math.Max(1e-6, 1 - acc));

    // The kinds of maps the report is by. The acc slices are by the map's top 50 acc (maps with fewer players in none).
    private static List<(string Label, Func<MapInfo, Target, bool> Filter)> Slices() => new()
    {
        ("all", (_, _) => true),
        ("mode Standard", (m, _) => m.Mode == "Standard"),
        ("mode OneSaber", (m, _) => m.Mode == "OneSaber"),
        ("mode other", (m, _) => m.Mode is not "Standard" and not "OneSaber"),
        ("top 50 acc >= 99%", (_, t) => t.TopAcc >= 0.99),
        ("top 50 acc 98-99%", (_, t) => t.TopAcc is >= 0.98 and < 0.99),
        ("top 50 acc 96.5-98%", (_, t) => t.TopAcc is >= 0.965 and < 0.98),
        ("top 50 acc < 96.5% (extreme)", (_, t) => t.TopAcc < 0.965),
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
        ("top 50 acc >= 99% and notes < 300", (m, t) => t.TopAcc >= 0.99 && m.Notes < 300),
    };

    // The speed report's slices, by modifier and by the map's nomod top 50 acc
    private static List<(string Label, Func<MapInfo, Target, bool> Filter)> SpeedSlices()
    {
        var slices = new List<(string Label, Func<MapInfo, Target, bool> Filter)> { ("nomod", (m, _) => m.Speed == "") };
        foreach (var speed in Speeds)
        {
            slices.Add((speed, (m, _) => m.Speed == speed));
            slices.Add(($"{speed}, nomod top 50 >= 98%", (m, t) => m.Speed == speed && t.TopAcc >= 0.98));
            slices.Add(($"{speed}, nomod top 50 96.5-98%", (m, t) => m.Speed == speed && t.TopAcc is >= 0.965 and < 0.98));
            slices.Add(($"{speed}, nomod top 50 < 96.5%", (m, t) => m.Speed == speed && t.TopAcc < 0.965));
        }
        return slices;
    }

    private static void Report(StringBuilder report, List<Target> targets, Dictionary<string, MapInfo> maps, List<Model> models,
        List<(string Label, Func<MapInfo, Target, bool> Filter)> slices)
    {
        report.AppendLine();
        report.AppendLine($"==== Map error, {targets.Count} maps, {targets.Sum(t => t.Scores)} scores");
        Row(report, "", models.Select(m => m.Name));
        Row(report, "  RMSE", models.Select((_, m) => Format(Rms(targets.Select(t => t.Errors[m])) * 100, "0.00")));
        Row(report, "  noise", models.Select(_ => Format(Math.Sqrt(targets.Average(t => t.Noise * t.Noise)) * 100, "0.00")));
        Row(report, "  above noise", models.Select((_, m) => Format(AboveNoise(targets, m) * 100, "0.00")));
        Row(report, "  mean |error|", models.Select((_, m) => Format(targets.Average(t => Math.Abs(t.Errors[m])) * 100, "0.00")));
        report.AppendLine();
        report.AppendLine($"By kind of map: RMSE / bias, noise, then each model's RMSE - {models[0].Name}'s, mean [95%] on the same resampled maps (paired).");
        report.AppendLine("An interval without 0 is a real difference. Negative = better than the first.");
        Row(report, "", models.Select(m => m.Name).Append("noise").Concat(models.Skip(1).Select(m => "vs first: " + m.Name)), 34);

        var random = new Random(1);
        foreach (var (label, filter) in slices)
        {
            var slice = targets.Where(t => filter(maps[t.Id], t)).ToArray();
            if (slice.Length < 5) continue;
            var cells = models.Select((_, m) => $"{Format(Rms(slice.Select(t => t.Errors[m])) * 100, "0.00")} / {Signed(slice.Average(t => t.Errors[m]) * 100)}").ToList();
            cells.Add(Format(Math.Sqrt(slice.Average(t => t.Noise * t.Noise)) * 100, "0.00"));
            for (int m = 1; m < models.Count; m++)
            {
                var differences = new double[Resamples];
                var sample = new Target[slice.Length];
                for (int r = 0; r < Resamples; r++)
                {
                    for (int k = 0; k < sample.Length; k++) sample[k] = slice[random.Next(slice.Length)];
                    differences[r] = (Rms(sample.Select(t => t.Errors[m])) - Rms(sample.Select(t => t.Errors[0]))) * 100;
                }
                Array.Sort(differences);
                cells.Add($"{Signed(differences.Average())} [{Signed(differences[(int)(Resamples * 0.025)])}, {Signed(differences[(int)(Resamples * 0.975) - 1])}]");
            }
            Row(report, $"  {label} ({slice.Length})", cells, 34);
        }
    }

    private static double AboveNoise(List<Target> targets, int model) =>
        Math.Sqrt(Math.Max(0, targets.Average(t => t.Errors[model] * t.Errors[model] - t.Noise * t.Noise)));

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

    // ---- Per map --------------------------------------------------------------------------------------------------------

    private static string Csv(List<Target> targets, Dictionary<string, MapInfo> maps, List<Model> models)
    {
        var csv = new StringBuilder();
        csv.AppendLine($"id,name,difficulty,mode,type,pass,notes,multi_swing_share,top{TopScores}_acc,scores,scores_acc,noise"
            + string.Concat(models.Select(m => $",predicted_{m.Name}")) + string.Concat(models.Select(m => $",error_{m.Name}"))
            + string.Concat(models.Select(m => $",reweight_{m.Name}")));
        string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        string Number(double value) => double.IsNaN(value) ? "" : value.ToString("0.#####", CultureInfo.InvariantCulture);
        foreach (var t in targets)
        {
            var map = maps[t.Id];
            csv.Append($"{t.Id},{Quote(map.Name)},{map.Difficulty},{map.Mode},{map.Type},{Number(map.Pass)},{map.Notes},{Number(map.Multi)},{Number(t.TopAcc)},{t.Scores},{Number(t.Acc)},{Number(t.Noise)}");
            foreach (var model in models) csv.Append(',').Append(model.Predicted.TryGetValue(t.Id, out double p) ? Number(p) : "");
            foreach (var error in t.Errors) csv.Append(',').Append(Number(error));
            foreach (var model in models) csv.Append(',').Append(model.LogReweight.TryGetValue(t.Id, out double r) ? Number(Math.Exp(r)) : "");
            csv.AppendLine();
        }
        return csv.ToString();
    }
}
