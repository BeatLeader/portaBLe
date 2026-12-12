using Microsoft.EntityFrameworkCore;
using portaBLe.Balance.Reweighting;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// How many players have the map as their best play by a margin, against the maps of its stars: what the acc reweighter limits
// (ReweightSettings.TopPlayShare...)
public static class TopPlaySharesRefresh
{
    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating top play shares");
        var stars = await dbContext.Leaderboards.AsNoTracking().Where(l => l.Stars > 0).ToDictionaryAsync(l => l.Id, l => l.Stars);
        var scores = await dbContext.Scores.AsNoTracking().Where(s => s.Pp > 0).Select(s => new { s.PlayerId, s.LeaderboardId, s.Pp }).ToListAsync();

        var playerCounts = new Dictionary<string, int>();
        var topCounts = new Dictionary<string, int>();
        foreach (var player in scores.Where(s => s.LeaderboardId != null && stars.ContainsKey(s.LeaderboardId)).GroupBy(s => s.PlayerId))
        {
            var plays = player.OrderByDescending(s => s.Pp).ToList();
            if (plays.Count < ReweightSettings.TopPlayShareMinScores) continue;
            foreach (var id in plays.Select(s => s.LeaderboardId).Distinct()) playerCounts[id] = playerCounts.GetValueOrDefault(id) + 1;
            if (plays[0].Pp - plays[1].Pp >= ReweightSettings.TopPlayMarginPp)
                topCounts[plays[0].LeaderboardId] = topCounts.GetValueOrDefault(plays[0].LeaderboardId) + 1;
        }

        var shares = playerCounts.Where(p => p.Value >= ReweightSettings.TopPlayShareMinPlayers)
            .ToDictionary(p => p.Key, p => (double)topCounts.GetValueOrDefault(p.Key) / p.Value);
        var updates = stars.Keys.Select(id =>
        {
            if (!shares.TryGetValue(id, out double share)) return new Leaderboard { Id = id };
            var near = shares.Where(other => Math.Abs(stars[other.Key] - stars[id]) <= ReweightSettings.TopPlayShareBandwidth)
                .Select(other => other.Value).OrderBy(v => v).ToList();
            double typical = Math.Max(near[near.Count / 2], ReweightSettings.TopPlayShareFloor);
            return new Leaderboard { Id = id, TopPlayShare = (float)share, TopPlayShareRelative = (float)(share / typical) };
        }).ToList();
        await dbContext.BulkUpdateAsync(updates, l => new { l.TopPlayShare, l.TopPlayShareRelative });
    }
}
