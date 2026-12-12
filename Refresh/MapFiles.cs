using beatleader_analyzer;
using portaBLe.DB;
using RatingAPI.Maps;
using System.Text.Json;

namespace portaBLe.Refresh;

// The maps folder (maps/, next to wwwroot), shared by everything that reads the maps themselves
public static class MapFiles
{
    private static readonly MapDownloader Maps = new("maps");

    // A leaderboard's difficulty, null when it can't be read. download: gets the map from BeatSaver when it's missing.
    public static LoadedDifficulty? Load(Leaderboard lb, bool download = true)
    {
        var folder = download ? Maps.Get(lb.Hash) : Maps.Find(lb.Hash);
        return folder == null ? null : MapLoader.FromFolder(folder, lb.ModeName, DifficultyRank.Of(lb.DifficultyName));
    }

    // Null: fewer than 20 notes
    public static beatleader_analyzer.BeatmapScanner.Data.Ratings? Analyze(LoadedDifficulty map) =>
        new Analyze().GetRating(map.Data, map.Mode, map.Difficulty, map.Bpm);

    // Reads something from every leaderboard's map, in parallel. Leaderboards whose map can't be read are left out.
    public static Dictionary<string, T> ReadAll<T>(IEnumerable<Leaderboard> leaderboards, Func<LoadedDifficulty, T?> read, bool download = true) where T : class
    {
        var results = new System.Collections.Concurrent.ConcurrentDictionary<string, T>();
        Parallel.ForEach(leaderboards, lb =>
        {
            try
            {
                if (Load(lb, download) is LoadedDifficulty map && read(map) is T result) results[lb.Id] = result;
            }
            catch (Exception e)
            {
                Console.WriteLine($"Can't read {lb.Hash} ({lb.ModeName} {lb.DifficultyName}): {e.Message}");
            }
        });
        return new Dictionary<string, T>(results);
    }

    // A difficulty's NJS from Info.dat alone, without parsing the map. Modes the map doesn't have (BeatLeader's custom ones)
    // use Standard, as they're rated. Null: not there.
    public static float? ReadNjs(Leaderboard lb)
    {
        if (Maps.Find(lb.Hash) is not string folder) return null;
        var file = new[] { "Info.dat", "info.dat" }.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
        if (file == null) return null;

        using var info = JsonDocument.Parse(File.ReadAllText(file));
        var difficulties = info.RootElement.TryGetProperty("difficultyBeatmaps", out _) ? DifficultiesV4(info.RootElement) : DifficultiesV2(info.RootElement);
        var named = difficulties.Where(d => string.Equals(d.Difficulty, lb.DifficultyName, StringComparison.OrdinalIgnoreCase)).ToList();
        float? Find(string mode) => named.Where(d => string.Equals(d.Mode, mode, StringComparison.OrdinalIgnoreCase)).Select(d => (float?)d.Njs).FirstOrDefault();
        return Find(lb.ModeName) ?? Find("Standard");
    }

    private static IEnumerable<(string? Mode, string? Difficulty, float Njs)> DifficultiesV2(JsonElement info) =>
        from set in info.GetProperty("_difficultyBeatmapSets").EnumerateArray()
        from difficulty in set.GetProperty("_difficultyBeatmaps").EnumerateArray()
        select (set.GetProperty("_beatmapCharacteristicName").GetString(), difficulty.GetProperty("_difficulty").GetString(),
            difficulty.GetProperty("_noteJumpMovementSpeed").GetSingle());

    private static IEnumerable<(string? Mode, string? Difficulty, float Njs)> DifficultiesV4(JsonElement info) =>
        from difficulty in info.GetProperty("difficultyBeatmaps").EnumerateArray()
        select (difficulty.GetProperty("characteristic").GetString(), difficulty.GetProperty("difficulty").GetString(),
            difficulty.GetProperty("noteJumpMovementSpeed").GetSingle());
}
