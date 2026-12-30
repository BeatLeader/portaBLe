using portaBLe.Refresh.Leaderboards;
using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Services;
using RatingAPI.Curves;
using RatingAPI.Pp;
using RatingAPI.Ratings;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace portaBLe.Refresh;

// The ratings of the leaderboards, from the maps (maps/ folder). RatingPipeline.Rescore then updates everything that follows
// from them.
public static class RatingsRefresh
{
    // RatingAPI's name of each stored speed modifier
    private static readonly (string Stored, string RatingApi)[] Modifiers = { ("SS", "SS"), ("FS", "FS"), ("SF", "SFS") };
    private static readonly string[] RatedModifiers = { "none", "SS", "FS", "SFS" };

    // Rates every leaderboard again (Analyzer and Acc AI, about 2 minutes; seconds for the maps in RatingCache). keepAccReweight: applies the acc reweighter's stored
    // multipliers to the new acc ratings. Otherwise they're cleared: raw ratings. accAiOnly: stores only what follows from the
    // Acc AI (predicted acc, acc rating, curve, stars, breakdowns) and keeps the stored Analyzer values (pass, tech, map
    // statistics...), after a change to the Acc AI alone.
    public static async Task Rerate(AppContext dbContext, bool keepAccReweight, bool accAiOnly = false)
    {
        var leaderboards = await dbContext.Leaderboards.Include(lb => lb.ModifiersRating).ToListAsync();
        Console.WriteLine($"Rating {leaderboards.Count} leaderboards");

        var breakdowns = new ConcurrentBag<LeaderboardBreakdown>();
        var timer = Stopwatch.StartNew();
        var cache = RatingCache.Open();
        Console.WriteLine(RatingCache.Disabled ? "Rating cache off (NORATINGCACHE=1)" : $"Rating cache {cache.Key}: {cache.Count} maps");
        int rated = 0, failed = 0, fromCache = 0;
        Parallel.ForEach(leaderboards, lb =>
        {
            try
            {
                if (cache.TryGet(lb, RatedModifiers, out var results, out var encoded)) Interlocked.Increment(ref fromCache);
                else
                {
                    var map = MapFiles.Load(lb) ?? throw new InvalidOperationException("no such map or difficulty");
                    results = MapRater.RateRaw(map, RatedModifiers);
                    encoded = results.Where(r => r.Value.Breakdown != null)
                        .ToDictionary(r => r.Key, r => MapBreakdown.Encode("", r.Value.Breakdown!));
                    cache.Add(lb, results, encoded);
                }
                MapRater.Finish(results);
                if (!keepAccReweight) lb.AccReweight = 0;
                if (accAiOnly) StoreAccAi(lb, results);
                else Store(lb, results);
                foreach (var (modifier, breakdown) in encoded) breakdowns.Add(WithId(breakdown, $"{lb.Id}/{modifier}"));
            }
            catch (Exception e)
            {
                Interlocked.Increment(ref failed);
                Console.WriteLine($"Can't rate {lb.Hash} ({lb.ModeName} {lb.DifficultyName}), its ratings are kept: {e.Message}");
            }
            int done = Interlocked.Increment(ref rated);
            if (done % 100 == 0 || done == leaderboards.Count)
            {
                var left = timer.Elapsed * ((leaderboards.Count - done) / (double)done);
                Console.WriteLine($"  {done}/{leaderboards.Count} rated, {left:mm\\:ss} left");
            }
        });

        cache.SaveIfChanged();
        await dbContext.SaveChangesAsync();
        await dbContext.LeaderboardBreakdowns.ExecuteDeleteAsync();
        await dbContext.BulkInsertAsync(breakdowns.ToList());
        Console.WriteLine($"Ratings done in {timer.Elapsed:mm\\:ss}, {fromCache} from the cache, {failed} failed");
    }

    private static LeaderboardBreakdown WithId(LeaderboardBreakdown b, string id) => new()
    {
        Id = id, Start = b.Start, SpeedMax = b.SpeedMax, TechMax = b.TechMax, AccMax = b.AccMax, Speed = b.Speed, Tech = b.Tech, Acc = b.Acc,
    };

    private static void Store(Leaderboard lb, Dictionary<string, RatingResult> results)
    {
        var nomod = results["none"];
        var map = nomod.LackMapCalculation;
        lb.PassRating = (float)map.PassRating;
        lb.TechRating = (float)map.TechRating;
        lb.PredictedAcc = (float)nomod.PredictedAcc;
        lb.AccRating = Reweighted(lb, (float)nomod.AccRating);
        lb.Curve = AccCurve.ToVectors(nomod.PointList);
        foreach (var (stored, ratingApi) in Modifiers)
        {
            var result = results[ratingApi];
            RatingMath.SetSpeedRatings(lb.ModifiersRating!, stored, new MapRatings(Reweighted(lb, (float)result.AccRating),
                (float)result.LackMapCalculation.PassRating, (float)result.LackMapCalculation.TechRating,
                AccCurve.ToVectors(result.PointList), (float)result.PredictedAcc));
        }
        RatingMath.SetStars(lb);

        lb.HitDistance = (float)map.HitDistance;
        lb.HardSwingRatio = (float)map.HardSwingRatio;
        lb.Duration = nomod.Length;
        lb.Njs = nomod.Njs;
        lb.NoteCount = map.NoteCount;
        lb.NoteSpan = (float)map.NoteSpan;
        lb.MultiPercentage = (float)map.MultiPercentage;
        lb.LinearPercent = (float)map.LinearPercentage;
        lb.PeakEbpm = (float)map.PeakEbpm;
        StoreStatistics(lb, map.Statistics);
    }

    // Store without the Analyzer's values: the new acc ratings, curves and predicted acc next to the stored pass and tech
    private static void StoreAccAi(Leaderboard lb, Dictionary<string, RatingResult> results)
    {
        var nomod = results["none"];
        lb.PredictedAcc = (float)nomod.PredictedAcc;
        lb.AccRating = Reweighted(lb, (float)nomod.AccRating);
        lb.Curve = AccCurve.ToVectors(nomod.PointList);
        foreach (var (stored, ratingApi) in Modifiers)
        {
            var result = results[ratingApi];
            var kept = RatingMath.SpeedRatings(lb.ModifiersRating!, stored, null)!.Value;
            RatingMath.SetSpeedRatings(lb.ModifiersRating!, stored, kept with
            {
                AccRating = Reweighted(lb, (float)result.AccRating),
                Curve = AccCurve.ToVectors(result.PointList),
                PredictedAcc = (float)result.PredictedAcc,
            });
        }
        RatingMath.SetStars(lb);
    }

    private static void StoreStatistics(Leaderboard lb, Analyzer.BeatmapScanner.Data.Statistics statistics)
    {
        lb.DodgeWalls = statistics.DodgeWalls;
        lb.CrouchWalls = statistics.CrouchWalls;
        lb.ParityErrors = statistics.ParityErrors;
        lb.BombAvoidances = statistics.BombAvoidances;
        lb.Inlines = statistics.Inlines;
    }

    private static float Reweighted(Leaderboard lb, float accRating) => (float)(accRating * RatingMath.AccReweightOf(lb));

    // The acc ratings and stars again from the stored predicted acc, pass and tech, after a change to the acc rating or pp
    // formula (the maps aren't rated again). Raw: the acc reweighter's multipliers are cleared.
    public static async Task RebuildAccRatings(AppContext dbContext)
    {
        Console.WriteLine("Rebuilding the acc ratings from the predicted acc");
        var leaderboards = await dbContext.Leaderboards.Include(lb => lb.ModifiersRating).ToListAsync();
        foreach (var lb in leaderboards)
        {
            lb.AccReweight = 0;
            float Rate(MapRatings r) => (float)AccRating.Rate(r.PredictedAcc, r.PassRating, r.TechRating, noteCount: lb.NoteCount);
            lb.AccRating = Rate(RatingMath.NomodRatings(lb));
            if (lb.ModifiersRating is ModifiersRating mod)
            {
                foreach (var modifier in RatingMath.SpeedModifiers)
                {
                    var ratings = RatingMath.SpeedRatings(mod, modifier, null)!.Value;
                    // The predicted acc, pass and tech are stored blended already (SpeedBlend)
                    float acc = (float)SpeedBlend.FewNotes(lb.AccRating, Rate(ratings), lb.NoteCount);
                    RatingMath.SetSpeedRatings(mod, modifier, ratings with { AccRating = acc });
                }
            }
            RatingMath.SetStars(lb);
        }
        await dbContext.SaveChangesAsync();
    }

    // The Analyzer's map statistics and the tags made from them, without rating the maps again. Maps that aren't in the maps
    // folder are left as they are.
    public static async Task StoreMapStatistics(AppContext dbContext)
    {
        var leaderboards = await MapKeys(dbContext);
        var ratings = MapFiles.ReadAll(leaderboards, MapFiles.Analyze, download: false);
        var updates = ratings.Select(r =>
        {
            var lb = new Leaderboard { Id = r.Key, LinearPercent = (float)r.Value.LinearPercentage, PeakEbpm = (float)r.Value.PeakSustainedEBPM };
            StoreStatistics(lb, r.Value.Statistics);
            return lb;
        }).ToList();
        await dbContext.BulkUpdateAsync(updates, lb =>
            new { lb.Inlines, lb.ParityErrors, lb.BombAvoidances, lb.DodgeWalls, lb.CrouchWalls, lb.LinearPercent, lb.PeakEbpm });
        Console.WriteLine($"Map statistics: {updates.Count} of {leaderboards.Count} leaderboards updated");
        await TagsRefresh.Run(dbContext);
    }

    // The NJS from Info.dat, for databases built before it was stored
    public static async Task StoreNjs(AppContext dbContext)
    {
        var leaderboards = await MapKeys(dbContext);
        var updates = leaderboards.Select(lb => (lb.Id, Njs: MapFiles.ReadNjs(lb))).Where(lb => lb.Njs != null)
            .Select(lb => new Leaderboard { Id = lb.Id, Njs = lb.Njs!.Value }).ToList();
        await dbContext.BulkUpdateAsync(updates, lb => new { lb.Njs });
        Console.WriteLine($"NJS: {updates.Count} of {leaderboards.Count} leaderboards updated");
    }

    // What finds a leaderboard's map (MapFiles)
    public static Task<List<Leaderboard>> MapKeys(AppContext dbContext) => dbContext.Leaderboards.AsNoTracking()
        .Select(lb => new Leaderboard { Id = lb.Id, Hash = lb.Hash, ModeName = lb.ModeName, DifficultyName = lb.DifficultyName })
        .ToListAsync();
}
