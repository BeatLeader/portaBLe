using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using RatingAPI.AccAi;

namespace portaBLe.Refresh.Leaderboards;

// The leaderboards' tags, from the Analyzer's map statistics and the ratings
public static class TagsRefresh
{
    public const float LinearPercentThreshold = 0.4f;
    public const float BombResetsPerMinuteThreshold = 4f;
    public const float InlinesPerMinuteThreshold = 8f;
    // Fitbeat: walls per second, a crouch counting a lot more than a dodge
    private const float FitbeatDodgeWallValue = 0.3f;
    private const float FitbeatCrouchWallValue = 5f;
    private const float FitbeatDensityThreshold = 0.15f;

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating tags");
        var leaderboards = await dbContext.Leaderboards.Select(l => new Leaderboard
        {
            Id = l.Id, Duration = l.Duration,
            LinearPercent = l.LinearPercent, DodgeWalls = l.DodgeWalls, CrouchWalls = l.CrouchWalls, BombAvoidances = l.BombAvoidances, Inlines = l.Inlines,
            AccRating = l.AccRating, PassRating = l.PassRating, TechRating = l.TechRating,
        }).ToListAsync();

        foreach (var map in leaderboards)
        {
            float minutes = map.Duration / 60;
            float walls = map.DodgeWalls * FitbeatDodgeWallValue + map.CrouchWalls * FitbeatCrouchWallValue;
            map.IsLinear = map.LinearPercent >= LinearPercentThreshold;
            map.IsFitbeat = map.Duration != 0 && walls / map.Duration >= FitbeatDensityThreshold;
            map.IsBombReset = minutes > 0 && map.BombAvoidances / minutes >= BombResetsPerMinuteThreshold;
            map.IsInline = minutes > 0 && map.Inlines / minutes >= InlinesPerMinuteThreshold;
            map.MapType = map.AccRating > 0 || map.PassRating > 0 ? MapTagger.Tag(map.AccRating, map.TechRating, map.PassRating) : null;
        }
        await dbContext.BulkUpdateAsync(leaderboards, l => new { l.IsLinear, l.IsFitbeat, l.IsBombReset, l.IsInline, l.MapType });
    }
}
