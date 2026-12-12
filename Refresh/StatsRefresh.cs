using Microsoft.EntityFrameworkCore;
using portaBLe.DB;

namespace portaBLe.Refresh;

// The Database Metrics page's numbers (Stats): one row per mode, and one for all of them (ModeName "")
public static class StatsRefresh
{
    private const int TopMaps = 50;

    private record MapScore(string LeaderboardId, float Pp);

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating the database statistics");
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Select(l => new Leaderboard
        {
            Id = l.Id, ModeName = l.ModeName, OutlierCount = l.OutlierCount, Count = l.Count,
            Megametric = l.Megametric, Megametric40 = l.Megametric40, Megametric75 = l.Megametric75, Megametric125 = l.Megametric125,
            Stars = l.Stars, AccRating = l.AccRating, PassRating = l.PassRating, TechRating = l.TechRating,
        }).ToListAsync();
        // The lowest pp count is at 600
        var scores = await dbContext.Scores.Where(s => s.Pp >= 600).Select(s => new MapScore(s.LeaderboardId, s.Pp)).ToListAsync();
        var players = await dbContext.Players.AsNoTracking().Where(p => p.Pp > 0)
            .Select(p => new Player { Pp = p.Pp, AccPp = p.AccPp, TechPp = p.TechPp, PassPp = p.PassPp }).ToListAsync();

        var modes = leaderboards.Select(l => l.ModeName).Distinct().Prepend("");
        var stats = modes.Select(mode => Calculate(mode, mode == "" ? leaderboards : leaderboards.Where(l => l.ModeName == mode).ToList(), scores, players)).ToList();

        await dbContext.Stats.ExecuteDeleteAsync();
        dbContext.Stats.AddRange(stats);
        await dbContext.SaveChangesAsync();
    }

    private static Stats Calculate(string mode, List<Leaderboard> leaderboards, List<MapScore> scores, List<Player> players)
    {
        var stats = new Stats { ModeName = mode };
        if (leaderboards.Count == 0) return stats;

        var withOutliers = leaderboards.Where(l => l.OutlierCount > 0).ToList();
        stats.TotalOutlier = withOutliers.Sum(l => l.OutlierCount);
        stats.AvgOutlierPercentage = withOutliers.Select(l => l.Count > 0 ? (float)l.OutlierCount / l.Count * 100 : 0).DefaultIfEmpty().Average();

        float TopAverage(Func<Leaderboard, float> metric) => leaderboards.Select(metric).OrderByDescending(v => v).Take(TopMaps).Average();
        stats.AvgMegametric = TopAverage(l => l.Megametric);
        stats.AvgMegametric40 = TopAverage(l => l.Megametric40);
        stats.AvgMegametric75 = TopAverage(l => l.Megametric75);
        stats.AvgMegametric125 = TopAverage(l => l.Megametric125);

        var ids = leaderboards.Select(l => l.Id).ToHashSet();
        var pps = scores.Where(s => ids.Contains(s.LeaderboardId)).Select(s => s.Pp).ToList();
        stats.PpCount600 = pps.Count(pp => pp >= 600);
        stats.PpCount700 = pps.Count(pp => pp >= 700);
        stats.PpCount800 = pps.Count(pp => pp >= 800);
        stats.PpCount900 = pps.Count(pp => pp >= 900);
        stats.PpCount1000 = pps.Count(pp => pp >= 1000);

        stats.HighestStarRating = leaderboards.Max(l => l.Stars);
        stats.HighestAccRating = leaderboards.Max(l => l.AccRating);
        stats.HighestPassRating = leaderboards.Max(l => l.PassRating);
        stats.HighestTechRating = leaderboards.Max(l => l.TechRating);

        // The players' are the same for every mode
        float[] Ranks(Func<Player, float> pp)
        {
            var ordered = players.Select(pp).OrderByDescending(v => v).ToList();
            return new[] { 1, 10, 100, 1000, 2000, 5000, 10000 }.Select(rank => rank <= ordered.Count ? ordered[rank - 1] : 0).ToArray();
        }
        if (Ranks(p => p.Pp) is [var pp1, var pp10, var pp100, var pp1000, var pp2000, var pp5000, var pp10000])
        {
            (stats.Top1PP, stats.Top10PP, stats.Top100PP, stats.Top1000PP) = (pp1, pp10, pp100, pp1000);
            (stats.Top2000PP, stats.Top5000PP, stats.Top10000PP) = (pp2000, pp5000, pp10000);
        }
        if (Ranks(p => p.AccPp) is [var acc1, var acc10, var acc100, var acc1000, var acc2000, var acc5000, var acc10000])
        {
            (stats.Top1AccPP, stats.Top10AccPP, stats.Top100AccPP, stats.Top1000AccPP) = (acc1, acc10, acc100, acc1000);
            (stats.Top2000AccPP, stats.Top5000AccPP, stats.Top10000AccPP) = (acc2000, acc5000, acc10000);
        }
        if (Ranks(p => p.TechPp) is [var tech1, var tech10, var tech100, var tech1000, var tech2000, var tech5000, var tech10000])
        {
            (stats.Top1TechPP, stats.Top10TechPP, stats.Top100TechPP, stats.Top1000TechPP) = (tech1, tech10, tech100, tech1000);
            (stats.Top2000TechPP, stats.Top5000TechPP, stats.Top10000TechPP) = (tech2000, tech5000, tech10000);
        }
        if (Ranks(p => p.PassPp) is [var pass1, var pass10, var pass100, var pass1000, var pass2000, var pass5000, var pass10000])
        {
            (stats.Top1PassPP, stats.Top10PassPP, stats.Top100PassPP, stats.Top1000PassPP) = (pass1, pass10, pass100, pass1000);
            (stats.Top2000PassPP, stats.Top5000PassPP, stats.Top10000PassPP) = (pass2000, pass5000, pass10000);
        }
        return stats;
    }
}
