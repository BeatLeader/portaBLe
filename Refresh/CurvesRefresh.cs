using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using RatingAPI.Maps;
using RatingAPI.Ratings;

namespace portaBLe.Refresh;

// The maps' acc curves from the stored predicted acc, after a change to RatingAPI's CurveSettings, without rating the maps
// again. RatingPipeline.Rescore then re-scores with them.
public static class CurvesRefresh
{
    // What a curve depends on besides the predicted acc
    public record MapCounts(double SliderShare, int NoteCount, double NoteSpan);

    public static async Task Regenerate(AppContext dbContext)
    {
        Console.WriteLine("Regenerating the acc curves");
        var leaderboards = await dbContext.Leaderboards.Include(lb => lb.ModifiersRating).ToListAsync();
        var counts = ReadCounts(leaderboards);
        foreach (var lb in leaderboards)
        {
            var map = counts.GetValueOrDefault(lb.Id) ?? new MapCounts(0, lb.NoteCount, lb.NoteSpan);
            lb.NoteCount = map.NoteCount;
            lb.NoteSpan = (float)map.NoteSpan;
            List<System.Numerics.Vector2> Curve(double predictedAcc, double speed) =>
                RatingMath.CurveOf(predictedAcc, map.SliderShare, map.NoteCount, map.NoteSpan / speed);

            lb.Curve = Curve(lb.PredictedAcc, 1);
            if (lb.ModifiersRating is not ModifiersRating mod) continue;
            mod.SSCurve = Curve(mod.SSPredictedAcc, 0.85);
            mod.FSCurve = Curve(mod.FSPredictedAcc, 1.2);
            mod.SFCurve = Curve(mod.SFPredictedAcc, 1.5);
        }
        await dbContext.SaveChangesAsync();
    }

    public static Dictionary<string, MapCounts> ReadCounts(IEnumerable<Leaderboard> leaderboards) =>
        MapFiles.ReadAll(leaderboards, map => new MapCounts(
            MapFiles.Analyze(map) is { } ratings ? MapRater.SliderShare(ratings) : 0, map.Data.Notes.Count, MapRater.NoteSpan(map.Data)));

    // The color note count and span alone, for databases built before they were stored
    public static async Task StoreNoteCounts(AppContext dbContext)
    {
        var leaderboards = await RatingsRefresh.MapKeys(dbContext);
        var counts = MapFiles.ReadAll(leaderboards, (LoadedDifficulty map) => new MapCounts(0, map.Data.Notes.Count, MapRater.NoteSpan(map.Data)));
        await dbContext.BulkUpdateAsync(
            counts.Select(c => new Leaderboard { Id = c.Key, NoteCount = c.Value.NoteCount, NoteSpan = (float)c.Value.NoteSpan }).ToList(),
            lb => new { lb.NoteCount, lb.NoteSpan });
        Console.WriteLine($"Note counts: {counts.Count} of {leaderboards.Count} leaderboards updated");
    }
}
