using Microsoft.EntityFrameworkCore;
using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// The worth (WorthMeasure) of every leaderboard and speed modifier
public static class WorthRefresh
{
    // WorthMean, WorthMedian, WorthP75 and WorthP90 (0: the mean)
    private static readonly double[] Quantiles = { 0, 0.5, 0.75, 0.9 };

    // The worth by player rank: from the previous rank to this one
    private static readonly int[] Ranks = { 20, 100, 1000, 3000, 10000 };
    private const int RankMinScores = 5;
    private const int RankMinPlays = 75;
    private const int RankMinNeighbours = 5;
    private const double RankNeighbourStars = 0.4498;

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating worth");
        await StoreWorth(dbContext);
        await StoreByQuantile(dbContext);
        await StoreByRank(dbContext);
    }

    // The worth alone (RatingPipeline's quick rescore), without the quantiles and ranks
    public static async Task RunQuick(AppContext dbContext)
    {
        Console.WriteLine("Recalculating worth");
        await StoreWorth(dbContext);
    }

    private static async Task StoreWorth(AppContext dbContext)
    {
        var worth = await WorthReports.OfLeaderboards(dbContext);
        await dbContext.BulkUpdateAsync(worth.Select(w => new Leaderboard { Id = w.Key, Worth = w.Value[0] }).ToList(), l => new { l.Worth });

        var modifierIds = await dbContext.Leaderboards.AsNoTracking().Where(l => l.ModifiersRating != null)
            .Select(l => new { l.Id, ModifiersId = l.ModifiersRating!.Id }).ToListAsync();
        var modifiers = modifierIds.Select(m => (m.ModifiersId, Worth: worth[m.Id]))
            .Select(m => new ModifiersRating { Id = m.ModifiersId, SSWorth = m.Worth[1], FSWorth = m.Worth[2], SFWorth = m.Worth[3] }).ToList();
        await dbContext.BulkUpdateAsync(modifiers, m => new { m.SSWorth, m.FSWorth, m.SFWorth });
    }

    private static async Task StoreByQuantile(AppContext dbContext)
    {
        var worth = await WorthReports.ByQuantile(dbContext, Quantiles);
        var updates = worth.Select(w => new Leaderboard
        {
            Id = w.Key,
            WorthMean = w.Value[0],
            WorthMedian = w.Value[1],
            WorthP75 = w.Value[2],
            WorthP90 = w.Value[3],
            WorthSpread = w.Value.All(v => v != null) ? w.Value.Max() - w.Value.Min() : null,
        }).ToList();
        await dbContext.BulkUpdateAsync(updates, l => new { l.WorthMean, l.WorthMedian, l.WorthP75, l.WorthP90, l.WorthSpread });
    }

    // What the map pays the players of each rank range (pp / top pp), against the maps of its stars
    private static async Task StoreByRank(AppContext dbContext)
    {
        int lastRank = Ranks[^1];
        var stars = await dbContext.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Stars);
        var scores = await dbContext.Scores
            .Where(s => s.Player.TopPp > 0 && s.Player.RankedPlayCount > RankMinPlays && s.Player.Rank > 0 && s.Player.Rank <= lastRank)
            .Select(s => new { s.LeaderboardId, s.Pp, s.Player.TopPp, s.Player.Rank, s.Modifiers })
            .ToListAsync();
        var nomodScores = scores.Where(s => s.LeaderboardId != null && stars.ContainsKey(s.LeaderboardId) && RatingMath.IsNomod(s.Modifiers))
            .ToLookup(s => Array.FindIndex(Ranks, rank => s.Rank <= rank));

        var updates = stars.Keys.ToDictionary(id => id, id => new float?[Ranks.Length]);
        for (int range = 0; range < Ranks.Length; range++)
        {
            var averages = nomodScores[range].GroupBy(s => s.LeaderboardId).Where(g => g.Count() >= RankMinScores)
                .ToDictionary(g => g.Key, g => g.Average(s => (double)(s.Pp / s.TopPp)));
            var points = averages.Select(a => (Stars: (double)stars[a.Key], a.Value)).ToList();
            foreach (var (id, average) in averages)
            {
                // Without enough other maps of its stars, the reference would mostly be the map itself
                double mapStars = stars[id];
                if (points.Count(p => Math.Abs(p.Stars - mapStars) <= RankNeighbourStars) - 1 < RankMinNeighbours) continue;
                double reference = WorthMeasure.Reference(points, mapStars);
                if (reference > 0) updates[id][range] = (float)(average / reference - 1);
            }
        }
        await dbContext.BulkUpdateAsync(updates.Select(u => new Leaderboard
        {
            Id = u.Key,
            WorthRank20 = u.Value[0],
            WorthRank100 = u.Value[1],
            WorthRank1000 = u.Value[2],
            WorthRank3000 = u.Value[3],
            WorthRank10000 = u.Value[4],
        }).ToList(), l => new { l.WorthRank20, l.WorthRank100, l.WorthRank1000, l.WorthRank3000, l.WorthRank10000 });
    }
}
