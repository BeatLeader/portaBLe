using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using System.Text.Json;

namespace portaBLe.Research;

// Puts the maps and top players of two databases side by side in wwwroot/model-comparison.json, small enough to share and to
// analyse outside portaBLe. Both databases need the same scores.
public static class ModelComparisonExport
{
    public const string FileName = "model-comparison.json";

    // Players ranked this high in either database
    private const int TopPlayers = 2000;

    private static readonly (string Name, int Digits, Func<MapRow, double> Value)[] MapValues =
    {
        ("PredictedAcc", 5, m => m.PredictedAcc),
        ("AccRating", 4, m => m.AccRating),
        ("PassRating", 4, m => m.PassRating),
        ("TechRating", 4, m => m.TechRating),
        ("Stars", 3, m => m.Stars),
        ("Megametric75", 4, m => m.Megametric75),
        ("BestPp", 1, m => m.BestPp),
    };

    private static readonly (string Name, int Digits, Func<Player, double> Value)[] PlayerValues =
    {
        ("Rank", 0, p => p.Rank),
        ("Pp", 1, p => p.Pp),
        ("PassPp", 1, p => p.PassPp),
        ("AccPp", 1, p => p.AccPp),
        ("TechPp", 1, p => p.TechPp),
        ("TopPp", 1, p => p.TopPp),
    };

    private record MapRow(string Id, string Name, string ModeName, string DifficultyName, float PredictedAcc, float AccRating,
        float PassRating, float TechRating, float Stars, float Megametric75, float BestPp);

    public static async Task Run(string webRootPath, string oldDatabase, string newDatabase)
    {
        using var oldDb = await Databases.OpenReadOnlyAsync(oldDatabase);
        using var newDb = await Databases.OpenReadOnlyAsync(newDatabase);

        var oldMaps = (await LoadMaps(oldDb)).ToDictionary(m => m.Id);
        var accuracies = await RatingFitExport.AccuraciesByMap(newDb);
        var maps = new List<object?[]>();
        foreach (var map in await LoadMaps(newDb))
        {
            if (!oldMaps.TryGetValue(map.Id, out var oldMap)) continue;
            var scores = accuracies.GetValueOrDefault(map.Id, Array.Empty<float>());
            maps.Add(new object?[]
                {
                    map.Id, map.Name, map.ModeName, map.DifficultyName, scores.Length,
                    Rounded(scores.Length > 0 ? scores.Average(a => (double)a) : 0, 5),
                    Rounded(scores.Length > 0 ? RatingFitExport.TopAverage(scores) : 0, 5),
                }
                .Concat(SideBySide(MapValues, oldMap, map)).ToArray());
        }

        var oldPlayers = await LoadTopPlayers(oldDb);
        var newPlayers = await LoadTopPlayers(newDb);
        var players = new List<object?[]>();
        foreach (var id in oldPlayers.Keys.Union(newPlayers.Keys))
        {
            // In the top of one database only: the other still has their rank
            var oldPlayer = oldPlayers.GetValueOrDefault(id) ?? await oldDb.Players.FindAsync(id);
            var newPlayer = newPlayers.GetValueOrDefault(id) ?? await newDb.Players.FindAsync(id);
            var known = newPlayer ?? oldPlayer!;
            players.Add(new object?[] { id, known.Name, known.RankedPlayCount }.Concat(SideBySide(PlayerValues, oldPlayer, newPlayer)).ToArray());
        }

        var path = Path.Combine(webRootPath, FileName);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            GeneratedAt = DateTime.UtcNow,
            OldDb = Path.GetFileName(oldDatabase),
            NewDb = Path.GetFileName(newDatabase),
            MapColumns = new[] { "Id", "Name", "Mode", "Difficulty", "Scores", "AverageAcc", "Top10PercentAcc" }.Concat(ColumnsOf(MapValues.Select(v => v.Name))),
            Maps = maps,
            PlayerColumns = new[] { "Id", "Name", "RankedPlayCount" }.Concat(ColumnsOf(PlayerValues.Select(v => v.Name))),
            Players = players,
        }));
        Console.WriteLine($"Compared {maps.Count} maps and {players.Count} players in {path}");
    }

    private static IEnumerable<string> ColumnsOf(IEnumerable<string> names) => names.SelectMany(name => new[] { "Old" + name, "New" + name });

    // 0 for the side that doesn't have it
    private static IEnumerable<object?> SideBySide<T>((string Name, int Digits, Func<T, double> Value)[] values, T? before, T? after) where T : class =>
        values.SelectMany(v => new object?[]
        {
            Rounded(before == null ? 0 : v.Value(before), v.Digits),
            Rounded(after == null ? 0 : v.Value(after), v.Digits),
        });

    private static async Task<List<MapRow>> LoadMaps(AppContext dbContext)
    {
        var bestPp = await dbContext.Scores.GroupBy(s => s.LeaderboardId)
            .Select(g => new { Id = g.Key, Best = g.Max(s => s.Pp) }).ToDictionaryAsync(g => g.Id, g => g.Best);
        return (await dbContext.Leaderboards.AsNoTracking().ToListAsync())
            .Select(l => new MapRow(l.Id, l.Name, l.ModeName, l.DifficultyName, l.PredictedAcc, l.AccRating, l.PassRating, l.TechRating,
                l.Stars, l.Megametric75, bestPp.GetValueOrDefault(l.Id))).ToList();
    }

    private static Task<Dictionary<string, Player>> LoadTopPlayers(AppContext dbContext) =>
        dbContext.Players.AsNoTracking().Where(p => p.Rank > 0 && p.Rank <= TopPlayers).ToDictionaryAsync(p => p.Id);

    // JSON can't hold NaN and infinity
    private static double Rounded(double value, int digits) => double.IsFinite(value) ? Math.Round(value, digits) : 0;
}
