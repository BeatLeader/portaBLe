using Analyzer.BeatmapScanner.Data;
using Microsoft.EntityFrameworkCore;
using portaBLe.Refresh;
using RatingAPI.Maps;
using System.IO.Compression;
using System.Text.Json;
using static System.FormattableString;

namespace portaBLe.Research;

// Compares the Analyzer's parity (and so its resets) and swing directions with what top players do in their replays. The maps
// are ParitySample's, and the replays are read by BLReplaysPrepare. Writes wwwroot/parity-check.json (the results) and
// parity-swings.json.gz (every swing, to fit the Analyzer on).
public static class ParityCheck
{
    private const string ResultFile = "parity-check.json";
    private const string SwingsFile = "parity-swings.json.gz";
    private const int ExamplesPerMap = 20;

    private static readonly string[] CutNames = { "up", "down", "left", "right", "up-left", "up-right", "down-left", "down-right", "dot" };

    // In the order of ExportedSwing. PlayerForehand is null when the players don't agree.
    private static readonly string[] SwingColumns =
    {
        "HeadSeconds", "TailSeconds", "HeadBeat", "TailBeat", "HeadX", "HeadY", "HeadCut", "TailX", "TailY", "TailCut", "Notes",
        "Direction", "AnalyzerBombAvoidance", "AnalyzerForehand", "PlayerForehand", "PlayerShare", "PlayerVotes",
        "BombsBefore", "ParityDirection", "PlayerAngle", "PlayerAngleSpread", "Chain", "AngleOffset",
        "ArcOffset", "AngleStrain", "RotationAmount", "SwingTech", "ParityErrors", "RollMinus", "RollPlus", "RepositioningDistance",
    };

    private record Bomb(float Beat, int X, int Y);

    private class MapResult
    {
        public ParityCounts Counts { get; } = new();
        // [seconds, hand, cut direction, the Analyzer's forehand, the players', players reset]
        public List<object[]> Disagreements { get; } = new();
        public List<object?[]>[] Swings { get; } = { new(), new() };
        public int SwingsInReplays { get; set; }
        public int SwingCount { get; set; }
        public double PassRating { get; init; }
        public double TechRating { get; init; }
        public int Replays { get; init; }
        public double PlayerConsistency { get; init; }
    }

    // parityFolder: BLReplaysPrepare's output, one file per leaderboard
    public static async Task Run(AppContext dbContext, string webRootPath, string parityFolder)
    {
        var files = Directory.EnumerateFiles(parityFolder, "*.json").ToDictionary(f => Path.GetFileNameWithoutExtension(f)!);
        var leaderboards = (await dbContext.Leaderboards.AsNoTracking().ToListAsync()).Where(lb => files.ContainsKey(lb.Id)).OrderBy(lb => lb.Stars).ToList();
        Console.WriteLine($"Checking the parity of {leaderboards.Count} maps");

        var results = new Dictionary<string, MapResult>();
        // One map at a time would be slow, and the players' notes of all of them don't fit in memory
        Parallel.ForEach(leaderboards, lb =>
        {
            try
            {
                var players = PlayerParity.FromFile(files[lb.Id]);
                if (players.Replays == 0 || MapFiles.Load(lb) is not { } map || Compare(map, players) is not { } result) return;
                lock (results) results[lb.Id] = result;
            }
            catch (Exception e)
            {
                Console.WriteLine($"Can't check {lb.Id}: {e.Message}");
            }
        });

        await WriteSwings(Path.Combine(webRootPath, SwingsFile), results);
        await WriteResults(Path.Combine(webRootPath, ResultFile), leaderboards.Where(lb => results.ContainsKey(lb.Id)).ToList(), results);
    }

    private static async Task WriteSwings(string path, Dictionary<string, MapResult> results)
    {
        await using var stream = new GZipStream(File.Create(path), CompressionLevel.Optimal);
        // Per map and hand (left, right), in time order
        await JsonSerializer.SerializeAsync(stream, new { Columns = SwingColumns, Maps = results.ToDictionary(r => r.Key, r => r.Value.Swings) });
    }

    private static async Task WriteResults(string path, List<DB.Leaderboard> leaderboards, Dictionary<string, MapResult> results)
    {
        ParityCounts all = new(), resetHeavy = new(), others = new();
        foreach (var result in results.Values)
        {
            all.Add(result.Counts);
            (result.Counts.IsResetHeavy ? resetHeavy : others).Add(result.Counts);
        }
        Console.WriteLine(Invariant($"Parity agreement {all.All.Agreement:0.000} (reset maps {resetHeavy.All.Agreement:0.000})"));
        Console.WriteLine(Invariant($"Resets: precision {all.All.ResetPrecision:0.000}, recall {all.All.ResetRecall:0.000}"));
        Console.WriteLine(Invariant($"Resets after bombs: precision {all.AfterBombs.ResetPrecision:0.000}, recall {all.AfterBombs.ResetRecall:0.000}"));
        foreach (var kind in new[] { "all", "arrow", "dot", "multi", "chain", "after bombs" })
        {
            if (all.Directions.TryGetValue(kind, out var errors))
                Console.WriteLine(Invariant($"Direction, {kind}: {errors.Count} swings, mean error {errors.MeanSize:0.0} degrees, {errors.Within30:0.000} within 30, {errors.Reversed:0.000} reversed"));
        }

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            GeneratedAt = DateTime.UtcNow,
            Summary = new { All = all.Summary(), ResetHeavyMaps = resetHeavy.Summary(), OtherMaps = others.Summary() },
            Maps = leaderboards.Select(lb =>
            {
                var result = results[lb.Id];
                return new
                {
                    lb.Id, lb.Name, lb.DifficultyName, Stars = Rounded(lb.Stars),
                    PassRating = Rounded(result.PassRating),
                    TechRating = Rounded(result.TechRating),
                    result.Replays,
                    MatchRate = Rounded((double)result.SwingsInReplays / Math.Max(1, result.SwingCount)),
                    PlayerConsistency = Rounded(result.PlayerConsistency),
                    ResetHeavy = result.Counts.IsResetHeavy,
                    Result = result.Counts.Summary(),
                    result.Disagreements,
                };
            }),
        }));
        Console.WriteLine($"Results of {results.Count} maps in {path}");
    }

    private static MapResult? Compare(LoadedDifficulty map, PlayerParity players)
    {
        var bombs = map.Data.Bombs.Select(b => new Bomb(b.BpmTime, b.x, b.y)).OrderBy(b => b.Beat).ToList();
        var ratings = MapFiles.Analyze(map);
        if (ratings == null) return null;
        var result = new MapResult
        {
            PassRating = ratings.PassRating,
            TechRating = ratings.TechRating,
            Replays = players.Replays,
            PlayerConsistency = players.Notes.Select(n => n.Share).DefaultIfEmpty().Average(),
        };
        foreach (var hand in ratings.SwingData.GroupBy(s => s.Cubes[0].Type).OrderBy(g => g.Key))
            CompareHand(hand.OrderBy(s => s.Cubes[0].Seconds), bombs, players, result);
        result.Disagreements.Sort((a, b) => ((double)a[0]).CompareTo((double)b[0]));
        return result;
    }

    private static void CompareHand(IEnumerable<SwingData> swings, List<Bomb> bombs, PlayerParity players, MapResult result)
    {
        // Null when the players don't agree on the previous swing: a reset can't be seen then
        (bool Players, bool Analyzer)? previous = null;
        float previousBeat = float.MinValue;
        foreach (var swing in swings)
        {
            var head = swing.Cubes[0];
            var bombsBefore = bombs.SkipWhile(b => b.Beat <= previousBeat).TakeWhile(b => b.Beat < head.BpmTime).ToList();
            previousBeat = swing.Cubes[^1].BpmTime;
            // The hand's own side and the middle
            bool afterBombs = bombsBefore.Any(b => head.Type == 0 ? b.X <= 2 : b.X >= 1);

            var note = Find(players, head);
            result.SwingCount++;
            if (note != null) result.SwingsInReplays++;
            result.Swings[head.Type].Add(ExportedSwing(swing, note, bombsBefore));
            if (note is { HasDirection: true }) AddDirection(result.Counts, swing, note, afterBombs);

            if (note?.Forehand is not bool forehand)
            {
                previous = null;
                continue;
            }
            if (swing.Cubes.Count > 1)
            {
                result.Counts.MultiNoteSwings++;
                if (swing.Cubes.Skip(1).Any(c => Find(players, c)?.Forehand is bool other && other != forehand)) result.Counts.SplitByPlayers++;
            }

            bool same = forehand == swing.Forehand;
            bool playerReset = previous?.Players == forehand;
            foreach (var counts in afterBombs ? new[] { result.Counts.All, result.Counts.AfterBombs } : new[] { result.Counts.All })
            {
                counts.AddSwing(same);
                if (previous != null) counts.AddPair(playerReset, previous?.Analyzer == swing.Forehand);
            }
            if (!same && result.Disagreements.Count < ExamplesPerMap)
                result.Disagreements.Add(new object[] { Rounded(head.Seconds), head.Type, head.CutDirection, swing.Forehand, forehand, playerReset });
            previous = (forehand, swing.Forehand);
        }
    }

    private static PlayerNote? Find(PlayerParity players, Cube cube) =>
        players.Find(new NoteKey(cube.X, cube.Y, cube.Type, cube.CutDirection), cube.Seconds);

    private static void AddDirection(ParityCounts counts, SwingData swing, PlayerNote note, bool afterBombs)
    {
        var head = swing.Cubes[0];
        double error = ((swing.Direction - note.Direction.Degrees) % 360 + 540) % 360 - 180;
        var kind = head.Chain ? "chain" : swing.Cubes.Count > 1 ? "multi" : head.CutDirection == 8 ? "dot" : "arrow";
        counts.AddDirection("all", error);
        counts.AddDirection(kind, error);
        if (afterBombs) counts.AddDirection("after bombs", error);
        if (note.Forehand is bool forehand) counts.AddDirection(forehand == swing.Forehand ? "parity right" : "parity wrong", error);
        if (kind == "arrow") counts.AddDirection($"arrow {(head.Type == 0 ? "L" : "R")} {CutNames[head.CutDirection]}", error);
        if (kind == "dot") counts.AddDirection($"dot {(swing.Forehand ? "forehand" : "backhand")}", error);
    }

    private static object?[] ExportedSwing(SwingData swing, PlayerNote? note, List<Bomb> bombsBefore)
    {
        Cube head = swing.Cubes[0], tail = swing.Cubes[^1];
        var direction = note is { Direction.Count: > 0 } ? note.Direction : null;
        return new object?[]
        {
            Rounded(head.Seconds), Rounded(tail.Seconds), Rounded(head.BpmTime), Rounded(tail.BpmTime), head.X, head.Y, head.CutDirection,
            tail.X, tail.Y, tail.CutDirection, swing.Cubes.Count, Rounded(swing.Direction), swing.BombAvoidance, swing.Forehand,
            note?.Forehand, Rounded(note?.Share ?? 0), note?.Votes ?? 0,
            bombsBefore.Select(b => new object[] { Rounded(b.Beat), b.X, b.Y }).ToList(),
            Rounded(head.ParityDirection), RoundedOrNull(direction?.Degrees), RoundedOrNull(direction?.Agreement), head.Chain, Rounded(head.AngleOffset),
            Rounded(swing.ArcOffset), Rounded(swing.AngleStrain), Rounded(swing.RotationAmount), Rounded(swing.SwingTech), swing.ParityErrors,
            RoundedOrNull(note == null ? null : PlayerNote.RollOf(note.RollMinus)), RoundedOrNull(note == null ? null : PlayerNote.RollOf(note.RollPlus)),
            Rounded(swing.RepositioningDistance),
        };
    }

    private static double? RoundedOrNull(double? value) => value is double v ? Rounded(v) : null;

    // JSON can't hold NaN and infinity
    private static double Rounded(double value) => double.IsFinite(value) ? Math.Round(value, 4) : 0;
}
