using Microsoft.EntityFrameworkCore;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// Every leaderboard's stars from its ratings and curve, with the current pp formula
public static class StarsRefresh
{
    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating stars");
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Include(l => l.ModifiersRating).ToListAsync();
        foreach (var leaderboard in leaderboards) RatingMath.SetStars(leaderboard);

        await dbContext.BulkUpdateAsync(leaderboards, l => new { l.Stars });
        var modifiers = leaderboards.Select(l => l.ModifiersRating).OfType<ModifiersRating>().ToList();
        await dbContext.BulkUpdateAsync(modifiers, m => new { m.SSStars, m.FSStars, m.SFStars });
    }
}
