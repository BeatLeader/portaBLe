using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using System.Globalization;
using System.Text;

namespace portaBLe.Research;

// How well each database's Acc AI predicts the accuracy players get, to compare Acc AI models. The maps' acc difficulty is
// measured from the scores alone (acc = player skill + map difficulty, fitted together), the same for every database, then
// compared with each database's predicted acc. The databases need the same scores. Also the size of the acc reweighter's
// multipliers: what it had to correct.
public static class AccAiEvaluation
{
    public const string CsvFile = "accai-eval.csv";

    // Scores under this accuracy are left out: barely passed, they say more about the player than about the map
    private const float MinAcc = 0.8f;
    private const int MinPlayerScores = 30;
    private const int MinItemScores = 10;
    // The best players by fitted skill, closest to who the Acc AI predicts (a good player's best run)
    private const int TopPlayers = 1000;
    private const int Iterations = 60;
    // A map's weight: its difficulty is noisy with few scores
    private const double WeightScores = 10;

    private static readonly string[] Speeds = { "SS", "FS", "SF" };
    // Modifiers that hardly change the accuracy. Scores with any other (DA, GN, PM, SC, NA...) or NF are left out.
    private static readonly HashSet<string> Harmless = new() { "NO", "NB" };

    private record ScoreRow(string PlayerId, string LeaderboardId, float Accuracy, string? Modifiers, int Timepost);
    private record MapInfo(string Id, string Name, string Difficulty, string Mode, string? Type, float Pass, int Notes);
    private record Model(string Name, Dictionary<(string Map, string Mod), float> Predicted, List<double> LogReweights);

    // The scores used, one entry per score
    private sealed class Data
    {
        public int[] Player = [];
        public int[] Item = [];
        public float[] Acc = [];
        public int PlayerCount, ItemCount;
        public List<(string Map, string Mod)> Items = new();
    }

    // Each item's difficulty (the accuracy an average player of the population gets), NaN when it has too few scores
    private sealed record Fit(string Name, double[] Difficulty, int[] Counts, double[] Skill, int Scores, int Players);

    public static async Task Run(string webRoot, IReadOnlyList<string> databases)
    {
        Console.WriteLine($"Reading the scores of {Path.GetFileName(databases[0])}");
        List<ScoreRow> scores;
        Dictionary<string, MapInfo> maps;
        using (var db = await Databases.OpenReadOnlyAsync(databases[0]))
        {
            scores = await db.Scores.AsNoTracking()
                .Select(s => new ScoreRow(s.PlayerId, s.LeaderboardId, s.Accuracy, s.Modifiers, s.Timepost)).ToListAsync();
            maps = (await db.Leaderboards.AsNoTracking()
                .Select(l => new { l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount }).ToListAsync())
                .ToDictionary(l => l.Id, l => new MapInfo(l.Id, l.Name, l.DifficultyName, l.ModeName, l.MapType, l.PassRating, l.NoteCount));
        }
        var firstYear = scores.GroupBy(s => s.LeaderboardId)
            .ToDictionary(g => g.Key, g => DateTimeOffset.FromUnixTimeSeconds(g.Min(s => s.Timepost)).Year);

        var models = new List<Model>();
        foreach (var path in databases)
        {
            using var db = await Databases.OpenReadOnlyAsync(path);
            int count = await db.Scores.CountAsync();
            if (count != scores.Count)
            {
                Console.WriteLine($"Warning: {Path.GetFileName(path)} has {count} scores, {Path.GetFileName(databases[0])} {scores.Count}: not the same scores");
            }
            models.Add(await ReadModel(db, Path.GetFileNameWithoutExtension(path)));
        }

        var data = Encode(scores);
        Console.WriteLine($"{data.Acc.Length} scores of {data.PlayerCount} players on {data.ItemCount} map and modifier pairs");
        var all = FitDifficulty(data, Enumerable.Range(0, data.Acc.Length), "All players");
        var top = TopOf(data, all);

        var report = new StringBuilder();
        foreach (var fit in new[] { top, all }) Report(report, fit, data, maps, firstYear, models);
        ReportReweight(report, models);
        Console.Write(report.ToString());

        var csv = Path.Combine(webRoot, CsvFile);
        await File.WriteAllTextAsync(csv, Csv(data, maps, firstYear, models, top, all));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "accai-eval.txt"), report.ToString());
        Console.WriteLine($"Saved {csv} and accai-eval.txt");
    }

    private static async Task<Model> ReadModel(AppContext db, string name)
    {
        var leaderboards = await db.Leaderboards.AsNoTracking().Include(l => l.ModifiersRating).ToListAsync();
        var predicted = new Dictionary<(string, string), float>();
        var reweights = new List<double>();
        foreach (var lb in leaderboards)
        {
            predicted[(lb.Id, "")] = lb.PredictedAcc;
            if (lb.ModifiersRating is ModifiersRating mod)
            {
                predicted[(lb.Id, "SS")] = mod.SSPredictedAcc;
                predicted[(lb.Id, "FS")] = mod.FSPredictedAcc;
                predicted[(lb.Id, "SF")] = mod.SFPredictedAcc;
            }
            if (lb.AccReweight > 0) reweights.Add(Math.Log(lb.AccReweight));
        }
        return new Model(name, predicted, reweights);
    }

    // The speed modifier of a score ("" = none), null when the score is left out
    private static string? ModOf(string? modifiers)
    {
        if (string.IsNullOrEmpty(modifiers)) return "";
        string speed = "";
        foreach (var modifier in modifiers.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Speeds.Contains(modifier))
            {
                if (speed != "") return null;
                speed = modifier;
            }
            else if (!Harmless.Contains(modifier)) return null;
        }
        return speed;
    }

    // The scores above MinAcc of players with MinPlayerScores of them, on items with MinItemScores
    private static Data Encode(List<ScoreRow> scores)
    {
        var kept = scores.Select(s => (Score: s, Mod: ModOf(s.Modifiers)))
            .Where(s => s.Mod != null && s.Score.Accuracy >= MinAcc && s.Score.Accuracy <= 1).ToList();
        for (int round = 0; round < 2; round++)
        {
            var players = kept.GroupBy(s => s.Score.PlayerId).Where(g => g.Count() >= MinPlayerScores).Select(g => g.Key).ToHashSet();
            kept = kept.Where(s => players.Contains(s.Score.PlayerId)).ToList();
            var items = kept.GroupBy(s => (s.Score.LeaderboardId, s.Mod)).Where(g => g.Count() >= MinItemScores).Select(g => g.Key).ToHashSet();
            kept = kept.Where(s => items.Contains((s.Score.LeaderboardId, s.Mod))).ToList();
        }

        var data = new Data();
        var playerIndex = new Dictionary<string, int>();
        var itemIndex = new Dictionary<(string, string), int>();
        data.Player = new int[kept.Count];
        data.Item = new int[kept.Count];
        data.Acc = new float[kept.Count];
        for (int i = 0; i < kept.Count; i++)
        {
            var (score, mod) = kept[i];
            if (!playerIndex.TryGetValue(score.PlayerId, out int player)) playerIndex[score.PlayerId] = player = playerIndex.Count;
            var key = (score.LeaderboardId, mod!);
            if (!itemIndex.TryGetValue(key, out int item))
            {
                itemIndex[key] = item = itemIndex.Count;
                data.Items.Add(key);
            }
            data.Player[i] = player;
            data.Item[i] = item;
            data.Acc[i] = score.Accuracy;
        }
        data.PlayerCount = playerIndex.Count;
        data.ItemCount = itemIndex.Count;
        return data;
    }

    // acc = skill[player] + difficulty[item], least squares by alternating means. The skills average 0 over the players.
    private static Fit FitDifficulty(Data data, IEnumerable<int> used, string name)
    {
        var scores = used.ToArray();
        var skill = new double[data.PlayerCount];
        var difficulty = new double[data.ItemCount];
        var itemCounts = new int[data.ItemCount];
        var playerCounts = new int[data.PlayerCount];
        foreach (int s in scores)
        {
            itemCounts[data.Item[s]]++;
            playerCounts[data.Player[s]]++;
        }
        var sums = new double[Math.Max(data.ItemCount, data.PlayerCount)];
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            Array.Clear(sums);
            foreach (int s in scores) sums[data.Item[s]] += data.Acc[s] - skill[data.Player[s]];
            for (int i = 0; i < data.ItemCount; i++) difficulty[i] = itemCounts[i] > 0 ? sums[i] / itemCounts[i] : 0;
            Array.Clear(sums);
            foreach (int s in scores) sums[data.Player[s]] += data.Acc[s] - difficulty[data.Item[s]];
            for (int p = 0; p < data.PlayerCount; p++) skill[p] = playerCounts[p] > 0 ? sums[p] / playerCounts[p] : 0;
        }
        int players = playerCounts.Count(c => c > 0);
        double mean = Enumerable.Range(0, data.PlayerCount).Where(p => playerCounts[p] > 0).Sum(p => skill[p]) / players;
        for (int p = 0; p < data.PlayerCount; p++) skill[p] = playerCounts[p] > 0 ? skill[p] - mean : double.NaN;
        for (int i = 0; i < data.ItemCount; i++) difficulty[i] = itemCounts[i] >= MinItemScores ? difficulty[i] + mean : double.NaN;
        return new Fit(name, difficulty, itemCounts, skill, scores.Length, players);
    }

    // The same fit on the scores of the TopPlayers best players of the first one
    private static Fit TopOf(Data data, Fit all)
    {
        var best = Enumerable.Range(0, data.PlayerCount).Where(p => !double.IsNaN(all.Skill[p]))
            .OrderByDescending(p => all.Skill[p]).Take(TopPlayers).ToHashSet();
        return FitDifficulty(data, Enumerable.Range(0, data.Acc.Length).Where(s => best.Contains(data.Player[s])), $"Top {TopPlayers} players");
    }

    // ---- Report ---------------------------------------------------------------------------------------------------------

    private record Point(int Item, double Difficulty, double Predicted, double Weight);

    private static List<Point> Points(Fit fit, Data data, Model model, string mod) => Enumerable.Range(0, data.ItemCount)
        .Where(i => data.Items[i].Mod == mod && !double.IsNaN(fit.Difficulty[i])
            && model.Predicted.TryGetValue(data.Items[i], out float p) && p > 0)
        .Select(i => new Point(i, fit.Difficulty[i], model.Predicted[data.Items[i]], fit.Counts[i] / (fit.Counts[i] + WeightScores)))
        .ToList();

    // Only the items every model predicts, so they're compared on the same maps
    private static List<Point>[] CommonPoints(Fit fit, Data data, List<Model> models, string mod)
    {
        var points = models.Select(m => Points(fit, data, m, mod)).ToArray();
        var common = points.Select(p => p.Select(x => x.Item).ToHashSet()).Aggregate((a, b) => { a.IntersectWith(b); return a; });
        return points.Select(p => p.Where(x => common.Contains(x.Item)).ToList()).ToArray();
    }

    private static void Report(StringBuilder report, Fit fit, Data data, Dictionary<string, MapInfo> maps,
        Dictionary<string, int> firstYear, List<Model> models)
    {
        report.AppendLine();
        report.AppendLine($"==== {fit.Name}: {fit.Scores} scores of {fit.Players} players. Difficulty = the acc an average player of them gets, from the scores alone.");
        report.AppendLine("Errors are of the map's difficulty from the predicted acc calibrated on the nomod maps (difficulty = a + b x predicted), in acc %. Bias > 0: players do better than predicted.");
        Row(report, "", models.Select(m => m.Name));

        var nomod = CommonPoints(fit, data, models, "");
        var calibrations = nomod.Select(Calibrate).ToArray();
        report.AppendLine($"Nomod, {nomod[0].Count} maps");
        Row(report, "  Pearson r", nomod.Select(p => Format(Pearson(p), "0.0000")));
        Row(report, "  Spearman", nomod.Select(p => Format(Spearman(p), "0.0000")));
        Row(report, "  RMSE %", nomod.Select((p, m) => Format(Rmse(p, calibrations[m]) * 100, "0.000")));
        Row(report, "  slope b", calibrations.Select(c => Format(c.B, "0.000")));
        Row(report, "  mean predicted - difficulty %", nomod.Select(p => Format(Mean(p, x => x.Predicted - x.Difficulty) * 100, "0.00")));
        var (rmse, spearman) = Bootstrap(nomod);
        Row(report, "  RMSE % - first's, 95%", rmse);
        Row(report, "  Spearman - first's, 95%", spearman);

        report.AppendLine("Nomod by kind of map: RMSE % / bias %");
        void Segment(string label, Func<MapInfo, bool> filter)
        {
            var points = nomod.Select(p => p.Where(x => maps.TryGetValue(data.Items[x.Item].Map, out var map) && filter(map)).ToList()).ToArray();
            if (points[0].Count < 10) return;
            Row(report, $"  {label} ({points[0].Count})", points.Select((p, m) =>
                $"{Format(Rmse(p, calibrations[m]) * 100, "0.000")} / {Format(Mean(p, x => Residual(x, calibrations[m])) * 100, "+0.000;-0.000")}"));
        }
        foreach (var type in new[] { "acc", "tech", "midspeed", "speed", "extreme" }) Segment($"type {type}", m => m.Type == type);
        foreach (var (from, to) in new[] { (0f, 2f), (2f, 4f), (4f, 6f), (6f, 8f), (8f, 100f) }) Segment($"pass {from}-{(to > 50 ? "" : to)}", m => m.Pass >= from && m.Pass < to);
        foreach (var (from, to) in new[] { (0, 300), (300, 800), (800, 1500), (1500, 1_000_000) }) Segment($"notes {from}-{(to > 100_000 ? "" : to)}", m => m.Notes >= from && m.Notes < to);
        foreach (int year in firstYear.Values.Distinct().Order()) Segment($"first score {year}", m => firstYear.GetValueOrDefault(m.Id) == year);
        Segment("OneSaber", m => m.Mode == "OneSaber");

        report.AppendLine("Speed modifiers, with the nomod calibration (the same pp formula pays them): r / RMSE % / bias %");
        foreach (var mod in Speeds)
        {
            var points = CommonPoints(fit, data, models, mod);
            if (points[0].Count < 10) continue;
            Row(report, $"  {mod} ({points[0].Count})", points.Select((p, m) =>
                $"{Format(Pearson(p), "0.000")} / {Format(Rmse(p, calibrations[m]) * 100, "0.000")} / {Format(Mean(p, x => Residual(x, calibrations[m])) * 100, "+0.000;-0.000")}"));
        }
    }

    private const int Resamples = 1000;

    // The difference of each model's RMSE and Spearman from the first model's, on the same resampled maps (paired, so the noise
    // of the maps' difficulty mostly cancels): mean [2.5%, 97.5%]. An interval that doesn't contain 0 is a real difference.
    private static (List<string> Rmse, List<string> Spearman) Bootstrap(List<Point>[] points)
    {
        var random = new Random(1);
        int n = points[0].Count, models = points.Length;
        var rmse = Enumerable.Range(0, models).Select(_ => new double[Resamples]).ToArray();
        var spearman = Enumerable.Range(0, models).Select(_ => new double[Resamples]).ToArray();
        var sample = new int[n];
        for (int r = 0; r < Resamples; r++)
        {
            for (int i = 0; i < n; i++) sample[i] = random.Next(n);
            for (int m = 0; m < models; m++)
            {
                var resampled = sample.Select(i => points[m][i]).ToList();
                rmse[m][r] = Rmse(resampled, Calibrate(resampled)) * 100;
                spearman[m][r] = Spearman(resampled);
            }
        }
        string Interval(double[][] values, int m, string format)
        {
            if (m == 0) return "";
            var differences = values[m].Zip(values[0], (a, b) => a - b).Order().ToArray();
            return $"{Format(differences.Average(), format)} [{Format(differences[(int)(Resamples * 0.025)], format)}, {Format(differences[(int)(Resamples * 0.975) - 1], format)}]";
        }
        return (Enumerable.Range(0, models).Select(m => Interval(rmse, m, "+0.000;-0.000")).ToList(),
            Enumerable.Range(0, models).Select(m => Interval(spearman, m, "+0.0000;-0.0000")).ToList());
    }

    private static void ReportReweight(StringBuilder report, List<Model> models)
    {
        report.AppendLine();
        report.AppendLine("==== Acc reweighter multipliers (what it corrected; none = not reweighted). Smaller = less to correct.");
        Row(report, "", models.Select(m => m.Name));
        Row(report, "  maps reweighted", models.Select(m => m.LogReweights.Count.ToString()));
        Row(report, "  mean |ln multiplier| %", models.Select(m => m.LogReweights.Count > 0 ? Format(m.LogReweights.Average(Math.Abs) * 100, "0.00") : "none"));
        Row(report, "  sd ln multiplier %", models.Select(m => m.LogReweights.Count > 1 ? Format(Sd(m.LogReweights) * 100, "0.00") : "none"));
        Row(report, "  share over 5%", models.Select(m => m.LogReweights.Count > 0 ? Format(m.LogReweights.Count(x => Math.Abs(x) > Math.Log(1.05)) / (double)m.LogReweights.Count * 100, "0.0") + "%" : "none"));
    }

    private static void Row(StringBuilder report, string label, IEnumerable<string> cells) =>
        report.AppendLine(label.PadRight(34) + string.Concat(cells.Select(c => c.PadLeft(28))));

    private static string Format(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    // ---- Statistics (weighted by the items' score counts) --------------------------------------------------------------------

    private record Calibration(double A, double B);

    private static Calibration Calibrate(List<Point> points)
    {
        double w = points.Sum(p => p.Weight);
        double mx = points.Sum(p => p.Weight * p.Predicted) / w, my = points.Sum(p => p.Weight * p.Difficulty) / w;
        double sxy = points.Sum(p => p.Weight * (p.Predicted - mx) * (p.Difficulty - my));
        double sxx = points.Sum(p => p.Weight * (p.Predicted - mx) * (p.Predicted - mx));
        double b = sxx > 0 ? sxy / sxx : 0;
        return new Calibration(my - b * mx, b);
    }

    private static double Residual(Point p, Calibration c) => p.Difficulty - (c.A + c.B * p.Predicted);

    private static double Mean(List<Point> points, Func<Point, double> value) =>
        points.Count == 0 ? double.NaN : points.Sum(p => p.Weight * value(p)) / points.Sum(p => p.Weight);

    private static double Rmse(List<Point> points, Calibration c) => Math.Sqrt(Mean(points, p => Residual(p, c) * Residual(p, c)));

    private static double Pearson(List<Point> points)
    {
        double w = points.Sum(p => p.Weight);
        double mx = points.Sum(p => p.Weight * p.Predicted) / w, my = points.Sum(p => p.Weight * p.Difficulty) / w;
        double sxy = 0, sxx = 0, syy = 0;
        foreach (var p in points)
        {
            sxy += p.Weight * (p.Predicted - mx) * (p.Difficulty - my);
            sxx += p.Weight * (p.Predicted - mx) * (p.Predicted - mx);
            syy += p.Weight * (p.Difficulty - my) * (p.Difficulty - my);
        }
        return sxy / Math.Sqrt(sxx * syy);
    }

    private static double Spearman(List<Point> points)
    {
        var x = Ranks(points.Select(p => p.Predicted).ToArray());
        var y = Ranks(points.Select(p => p.Difficulty).ToArray());
        return Pearson(points.Select((p, i) => new Point(p.Item, y[i], x[i], 1)).ToList());
    }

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

    private static double Sd(List<double> values)
    {
        double mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
    }

    // ---- Per map --------------------------------------------------------------------------------------------------------

    private static string Csv(Data data, Dictionary<string, MapInfo> maps, Dictionary<string, int> firstYear, List<Model> models, Fit top, Fit all)
    {
        var csv = new StringBuilder();
        csv.AppendLine("id,modifier,name,difficulty,mode,type,pass,notes,first_score_year,top_scores,top_difficulty,all_scores,all_difficulty"
            + string.Concat(models.Select(m => $",predicted_{m.Name}")));
        string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        string Number(double value) => double.IsNaN(value) ? "" : value.ToString("0.#####", CultureInfo.InvariantCulture);
        for (int i = 0; i < data.ItemCount; i++)
        {
            var (id, mod) = data.Items[i];
            if (!maps.TryGetValue(id, out var map)) continue;
            csv.Append($"{id},{mod},{Quote(map.Name)},{map.Difficulty},{map.Mode},{map.Type},{Number(map.Pass)},{map.Notes},{firstYear.GetValueOrDefault(id)}");
            csv.Append($",{top.Counts[i]},{Number(top.Difficulty[i])},{all.Counts[i]},{Number(all.Difficulty[i])}");
            foreach (var model in models) csv.Append(',').Append(model.Predicted.TryGetValue(data.Items[i], out float p) ? Number(p) : "");
            csv.AppendLine();
        }
        return csv.ToString();
    }
}
