using beatleader_analyzer;
using portaBLe.Commands;
using portaBLe.DB;
using RatingAPI.Ratings;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace portaBLe.Refresh;

/// <summary>
/// The slow part of rating a map (MapRater.RateRaw: the Analyzer and the Acc AI), kept on disk by map and modifier, so rating
/// again after a change to the acc rating, curves, speed blend or pp formula takes seconds. One file per key
/// (rating-cache/&lt;key&gt;.json.gz): a hash of the Analyzer and Parser builds, the Analyzer's settings (Tech., Pass., Jumps.,
/// Parity), the Acc AI model and Version. A change to any of them uses another file, so nothing stale is read.
/// </summary>
public sealed class RatingCache
{
    // Bump after changing RatingAPI code that RateRaw runs: the Acc AI's inputs (AccAi), MapLoader, MapRater's raw part,
    // RatingBreakdown. The Analyzer, Parser, model and settings are in the key already.
    public const int Version = 1;

    public static readonly string Folder = Path.Combine(Directory.GetCurrentDirectory(), "rating-cache");
    // NORATINGCACHE=1: rate every map again, as before the cache
    public static bool Disabled => Environment.GetEnvironmentVariable("NORATINGCACHE") == "1";

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private readonly string path;
    private readonly ConcurrentDictionary<string, Dictionary<string, Entry>> entries;
    private int added;

    public string Key { get; }
    public int Count => entries.Count;

    // A modifier's raw ratings (RatingResult before MapRater.Finish) and its stored breakdown
    public sealed class Entry
    {
        public double PredictedAcc;
        public LackMapCalculation Map = new();
        public float Length, Njs;
        public double Speed = 1;
        public LeaderboardBreakdown? Breakdown;
    }

    private RatingCache(string key, ConcurrentDictionary<string, Dictionary<string, Entry>> entries)
    {
        Key = key;
        path = Path.Combine(Folder, $"{key}.json.gz");
        this.entries = entries;
    }

    public static RatingCache Open()
    {
        string key = ComputeKey();
        var file = Path.Combine(Folder, $"{key}.json.gz");
        var entries = new ConcurrentDictionary<string, Dictionary<string, Entry>>();
        if (!Disabled && File.Exists(file))
        {
            try
            {
                using var stream = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Entry>>>(stream, Json);
                if (loaded != null) entries = new ConcurrentDictionary<string, Dictionary<string, Entry>>(loaded);
            }
            catch (Exception e)
            {
                Console.WriteLine($"Can't read the rating cache {file}, rating every map: {e.Message}");
            }
        }
        return new RatingCache(key, entries);
    }

    // The same map can be on several leaderboards and databases: by hash, mode and difficulty
    private static string MapKey(Leaderboard lb) => $"{lb.Hash?.ToUpperInvariant()}/{lb.ModeName}/{lb.DifficultyName}";

    // The raw results by modifier name and their breakdowns by modifier name, if every modifier asked for is cached
    public bool TryGet(Leaderboard lb, IReadOnlyCollection<string> modifiers, out Dictionary<string, RatingResult> results,
        out Dictionary<string, LeaderboardBreakdown> breakdowns)
    {
        results = new();
        breakdowns = new();
        if (Disabled || !entries.TryGetValue(MapKey(lb), out var cached) || !modifiers.All(cached.ContainsKey)) return false;
        foreach (var modifier in modifiers)
        {
            var entry = cached[modifier];
            results[modifier] = new RatingResult
            {
                PredictedAcc = entry.PredictedAcc,
                LackMapCalculation = Copy(entry.Map),
                Length = entry.Length,
                Njs = entry.Njs,
                Speed = entry.Speed,
            };
            if (entry.Breakdown != null) breakdowns[modifier] = entry.Breakdown;
        }
        return true;
    }

    // raw: MapRater.RateRaw's results, before Finish changes them
    public void Add(Leaderboard lb, Dictionary<string, RatingResult> raw, Dictionary<string, LeaderboardBreakdown> breakdowns)
    {
        if (Disabled) return;
        entries[MapKey(lb)] = raw.ToDictionary(r => r.Key, r => new Entry
        {
            PredictedAcc = r.Value.PredictedAcc,
            Map = Copy(r.Value.LackMapCalculation),
            Length = r.Value.Length,
            Njs = r.Value.Njs,
            Speed = r.Value.Speed,
            Breakdown = breakdowns.GetValueOrDefault(r.Key),
        });
        Interlocked.Increment(ref added);
    }

    public void SaveIfChanged()
    {
        if (Disabled || added == 0) return;
        Directory.CreateDirectory(Folder);
        var temporary = path + ".tmp";
        using (var stream = new GZipStream(File.Create(temporary), CompressionLevel.Fastest))
        {
            JsonSerializer.Serialize(stream, new Dictionary<string, Dictionary<string, Entry>>(entries), Json);
        }
        File.Move(temporary, path, overwrite: true);
        Console.WriteLine($"Rating cache: {added} maps added, {entries.Count} in {Path.GetFileName(path)}");
    }

    // The speed blend changes the pass and tech of the results: the cache keeps its own copy
    private static LackMapCalculation Copy(LackMapCalculation map) => new()
    {
        PassRating = map.PassRating,
        TechRating = map.TechRating,
        MultiPercentage = map.MultiPercentage,
        LinearPercentage = map.LinearPercentage,
        SliderPercentage = map.SliderPercentage,
        HitDistance = map.HitDistance,
        HardSwingRatio = map.HardSwingRatio,
        NoteCount = map.NoteCount,
        NoteSpan = map.NoteSpan,
        PeakEbpm = map.PeakEbpm,
        OneSaber = map.OneSaber,
        Statistics = map.Statistics,
    };

    private static string ComputeKey()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string text) => hash.AppendData(Encoding.UTF8.GetBytes(text + "\n"));
        void AddFile(string file) => hash.AppendData(File.ReadAllBytes(file));

        Add($"version {Version}");
        AddFile(typeof(Analyze).Assembly.Location);
        AddFile(typeof(Parser.Map.Difficulty.V3.Base.DifficultyV3).Assembly.Location);
        foreach (var (name, value) in CommandSettings.AnalyzerSettings()) Add($"{name}={value}");

        // The Acc AI model: ACCAI_MODEL's file, or the one embedded in RatingAPI
        if (Environment.GetEnvironmentVariable("ACCAI_MODEL") is { Length: > 0 } model) AddFile(model);
        else
        {
            var assembly = typeof(MapRater).Assembly;
            using var stream = assembly.GetManifestResourceStream("RatingAPI.model_sleep_bl.onnx")
                ?? throw new FileNotFoundException("model_sleep_bl.onnx isn't embedded in RatingAPI");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            hash.AppendData(memory.ToArray());
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();
    }
}
