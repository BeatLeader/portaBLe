using Analyzer.BeatmapScanner.Data;
using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Refresh;
using RatingAPI.Maps;
using System.Text.Json;

namespace portaBLe.Research;

// Exports the data the pass, tech and modifier formulas are fitted on, outside portaBLe. Nothing is written to the database.
public static class RatingFitExport
{
    private static readonly string[] SwingFields =
    {
        "Seconds", "Hand", "SwingFrequency", "HitDistance", "AngleStrain", "RepositioningDistance", "RotationAmount",
        "NjsBuff", "WallBuff", "SwingDiff", "Flags",
    };

    [Flags]
    private enum SwingFlags { ParityError = 1, Stream = 2, Linear = 4, FalsePositive = 8, Dot = 16, MultiNote = 32, BombAvoidance = 64 }

    private record AnalyzedMap(float[] Swings, int SwingCount, double PassRating, double TechRating);

    // Every swing of the Standard maps with enough scores, next to their scores' accuracy. rating-fit.json has one row per map,
    // with the place of its swings in rating-fit.bin (SwingFields.Length float32 per swing, in time order).
    public static async Task Run(AppContext dbContext, string webRootPath, int minScores = 50)
    {
        var accuracies = await AccuraciesByMap(dbContext);
        var leaderboards = (await dbContext.Leaderboards.AsNoTracking().Where(lb => lb.ModeName == "Standard").ToListAsync())
            .Where(lb => accuracies.TryGetValue(lb.Id, out var scores) && scores.Length >= minScores)
            .OrderBy(lb => lb.Id).ToList();
        var analyzed = MapFiles.ReadAll(leaderboards, AnalyzeSwings);

        var rows = new List<object?[]>();
        long swingOffset = 0;
        using (var writer = new BinaryWriter(File.Create(Path.Combine(webRootPath, "rating-fit.bin"))))
        {
            foreach (var lb in leaderboards)
            {
                if (!analyzed.TryGetValue(lb.Id, out var map)) continue;
                var scores = accuracies[lb.Id];
                rows.Add(new object?[]
                {
                    lb.Id, lb.Name, lb.DifficultyName, scores.Length, Rounded(TopAverage(scores)), Rounded(scores.Average(a => (double)a)),
                    Rounded(lb.PredictedAcc), Rounded(lb.AccRating), Rounded(lb.Stars), Rounded(map.PassRating), Rounded(map.TechRating),
                    lb.Duration, swingOffset, map.SwingCount,
                });
                foreach (var value in map.Swings) writer.Write(value);
                swingOffset += map.SwingCount;
            }
        }
        await WriteJson(webRootPath, "rating-fit.json", new
        {
            GeneratedAt = DateTime.UtcNow,
            SwingFields,
            Flags = Enum.GetValues<SwingFlags>().ToDictionary(f => f.ToString(), f => (int)f),
            Columns = new[]
            {
                "Id", "Name", "Difficulty", "Scores", "Top10PercentAcc", "AverageAcc", "PredictedAcc", "AccRating", "Stars",
                "PassRating", "TechRating", "Duration", "SwingOffset", "SwingCount",
            },
            Maps = rows,
        });
        Console.WriteLine($"Exported {swingOffset} swings of {rows.Count} maps");
    }

    private static AnalyzedMap? AnalyzeSwings(LoadedDifficulty map)
    {
        var ratings = MapFiles.Analyze(map);
        if (ratings == null || ratings.SwingData.Count == 0) return null;
        var swings = ratings.SwingData.OrderBy(s => s.Cubes[0].Seconds).ThenBy(s => s.Cubes[0].Type);
        return new AnalyzedMap(swings.SelectMany(FieldsOf).ToArray(), ratings.SwingData.Count, ratings.PassRating, ratings.TechRating);
    }

    // In the order of SwingFields
    private static float[] FieldsOf(SwingData swing)
    {
        var head = swing.Cubes[0];
        var flags = (swing.ParityErrors ? SwingFlags.ParityError : 0) | (swing.IsStream ? SwingFlags.Stream : 0)
            | (swing.IsLinear ? SwingFlags.Linear : 0) | (swing.FalsePositive ? SwingFlags.FalsePositive : 0)
            | (swing.Cubes.Count == 1 && head.CutDirection == 8 ? SwingFlags.Dot : 0)
            | (swing.Cubes.Count > 1 ? SwingFlags.MultiNote : 0) | (swing.BombAvoidance ? SwingFlags.BombAvoidance : 0);
        return new[]
        {
            head.Seconds, head.Type, (float)swing.SwingFrequency, (float)swing.HitDistance, (float)swing.AngleStrain,
            (float)swing.RepositioningDistance, (float)swing.RotationAmount, (float)swing.NjsBuff, (float)swing.WallBuff,
            (float)swing.SwingDiff, (float)flags,
        };
    }

    // Every score, to estimate how hard maps are with their players taken into account. rating-fit-scores.bin has 4 values per
    // score: player index (int32), leaderboard index (int32), accuracy (float32), modifiers index + 65536 for an FC (int32).
    // The indexes are positions in the lists of rating-fit-scores.json.
    public static async Task RunScores(AppContext dbContext, string webRootPath)
    {
        var scores = await dbContext.Scores.AsNoTracking()
            .Where(s => s.Accuracy > 0 && s.Accuracy <= 1)
            .Select(s => new { s.PlayerId, s.LeaderboardId, s.Accuracy, s.Modifiers, s.FC }).ToListAsync();
        var players = new Dictionary<string, int>();
        var leaderboards = new Dictionary<string, int>();
        var modifiers = new Dictionary<string, int>();
        static int IndexOf(Dictionary<string, int> indexes, string key)
        {
            if (!indexes.TryGetValue(key, out int index)) indexes[key] = index = indexes.Count;
            return index;
        }

        using (var writer = new BinaryWriter(File.Create(Path.Combine(webRootPath, "rating-fit-scores.bin"))))
        {
            foreach (var score in scores)
            {
                writer.Write(IndexOf(players, score.PlayerId));
                writer.Write(IndexOf(leaderboards, score.LeaderboardId));
                writer.Write(score.Accuracy);
                writer.Write(IndexOf(modifiers, score.Modifiers ?? "") | (score.FC ? 1 << 16 : 0));
            }
        }
        static List<string> Keys(Dictionary<string, int> indexes) => indexes.OrderBy(p => p.Value).Select(p => p.Key).ToList();
        await WriteJson(webRootPath, "rating-fit-scores.json",
            new { GeneratedAt = DateTime.UtcNow, Players = Keys(players), Leaderboards = Keys(leaderboards), Modifiers = Keys(modifiers) });
        Console.WriteLine($"Exported {scores.Count} scores of {players.Count} players");
    }

    // Every map's stored ratings without modifier and with each speed modifier, in rating-fit-modifiers.json (read by
    // modifier_check.py, with RunScores)
    public static async Task RunModifiers(AppContext dbContext, string webRootPath)
    {
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Include(lb => lb.ModifiersRating).ToListAsync();
        var rows = leaderboards.Select(lb =>
        {
            var mod = lb.ModifiersRating;
            return new object?[]
            {
                lb.Id, lb.Name, lb.DifficultyName, lb.ModeName, lb.Stars, lb.PassRating, lb.TechRating, lb.AccRating, lb.PredictedAcc,
                mod?.SSStars, mod?.SSPassRating, mod?.SSTechRating, mod?.SSAccRating, mod?.SSPredictedAcc,
                mod?.FSStars, mod?.FSPassRating, mod?.FSTechRating, mod?.FSAccRating, mod?.FSPredictedAcc,
                mod?.SFStars, mod?.SFPassRating, mod?.SFTechRating, mod?.SFAccRating, mod?.SFPredictedAcc,
                lb.Njs > 0 ? lb.Njs : MapFiles.ReadNjs(lb) ?? 0,
            };
        }).ToList();
        var ratings = new[] { "Stars", "PassRating", "TechRating", "AccRating", "PredictedAcc" };
        var columns = new[] { "Id", "Name", "Difficulty", "Mode" }
            .Concat(new[] { "", "SS", "FS", "SF" }.SelectMany(modifier => ratings.Select(rating => modifier + rating))).Append("Njs");
        await WriteJson(webRootPath, "rating-fit-modifiers.json", new { GeneratedAt = DateTime.UtcNow, Columns = columns, Rows = rows });
        Console.WriteLine($"Exported the modifier ratings of {rows.Count} maps");
    }

    // Every wall of the Standard maps, and the dodges and crouches the Analyzer makes of them, in wall-fit.json. A wall is
    // [seconds, duration, x, y, width, height].
    public static async Task RunWalls(AppContext dbContext, string webRootPath)
    {
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Where(lb => lb.ModeName == "Standard").ToListAsync();
        static List<object[]> Rows(IEnumerable<Parser.Map.Difficulty.V3.Grid.Wall> walls) => walls
            .Select(w => new object[] { Rounded(w.Seconds), Rounded(w.DurationInSeconds), w.x, w.y, w.Width, w.Height }).ToList();

        var walls = MapFiles.ReadAll(leaderboards, map =>
        {
            // Before the analysis, which may change them
            var all = Rows(map.Data.Walls.OrderBy(w => w.Seconds));
            var ratings = MapFiles.Analyze(map);
            return ratings == null ? null : new { PassRating = Rounded(ratings.PassRating), All = all, Dodges = Rows(ratings.DodgeWalls), Crouches = Rows(ratings.CrouchWalls) };
        });
        var maps = leaderboards.Where(lb => walls.ContainsKey(lb.Id)).Select(lb => new
        {
            lb.Id, lb.Name, lb.DifficultyName, lb.Duration,
            Pass = walls[lb.Id].PassRating, Walls = walls[lb.Id].All, walls[lb.Id].Dodges, walls[lb.Id].Crouches,
        }).ToList();
        await WriteJson(webRootPath, "wall-fit.json", new { GeneratedAt = DateTime.UtcNow, Maps = maps });
        Console.WriteLine($"Exported the walls of {maps.Count} maps");
    }

    // Every map's accuracies, best first
    internal static async Task<Dictionary<string, float[]>> AccuraciesByMap(AppContext dbContext) =>
        (await dbContext.Scores.AsNoTracking().Where(s => s.Accuracy > 0 && s.Accuracy <= 1)
            .Select(s => new { s.LeaderboardId, s.Accuracy }).ToListAsync())
        .GroupBy(s => s.LeaderboardId)
        .ToDictionary(g => g.Key, g => g.Select(s => s.Accuracy).OrderByDescending(a => a).ToArray());

    // Of the best 10%
    internal static double TopAverage(float[] bestFirst) =>
        bestFirst.Take(Math.Max(1, (int)Math.Ceiling(bestFirst.Length * 0.1))).Average(a => (double)a);

    private static Task WriteJson(string webRootPath, string fileName, object value) =>
        File.WriteAllTextAsync(Path.Combine(webRootPath, fileName), JsonSerializer.Serialize(value));

    // JSON can't hold NaN and infinity
    private static double Rounded(double value) => double.IsFinite(value) ? Math.Round(value, 5) : 0;
}
