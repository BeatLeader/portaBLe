using Microsoft.EntityFrameworkCore;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// Outliers: among a player's best plays, those above a large drop in pp
public static class OutliersRefresh
{
    private const int MinScores = 100;
    private const int TopPlays = 10;
    private const float MinDropPercent = 8f;

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating outliers");
        var scores = await dbContext.Scores.Where(s => s.Pp > 0).Select(s => new { s.PlayerId, s.LeaderboardId, s.Pp }).ToListAsync();
        var outlierCounts = new Dictionary<string, int>();
        foreach (var player in scores.GroupBy(s => s.PlayerId).Where(g => g.Count() >= MinScores))
        {
            var top = player.Select(s => s.Pp).OrderByDescending(pp => pp).Take(TopPlays).ToList();
            int drop = Enumerable.Range(0, top.Count - 1).FirstOrDefault(i => (top[i] - top[i + 1]) / top[i + 1] * 100f > MinDropPercent, -1);
            if (drop < 0) continue;
            foreach (var score in player.Where(s => s.Pp >= top[drop])) outlierCounts[score.LeaderboardId] = outlierCounts.GetValueOrDefault(score.LeaderboardId) + 1;
        }

        var ids = await dbContext.Leaderboards.Select(l => l.Id).ToListAsync();
        await dbContext.BulkUpdateAsync(ids.Select(id => new Leaderboard { Id = id, OutlierCount = outlierCounts.GetValueOrDefault(id) }).ToList(), l => new { l.OutlierCount });
    }
}
