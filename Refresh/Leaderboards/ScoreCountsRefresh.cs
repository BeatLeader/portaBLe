using Microsoft.EntityFrameworkCore;
using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// Score counts, averages and the Megametric of every leaderboard
public static class ScoreCountsRefresh
{
    private const int Top250ProfileSize = 40;
    private const int MinPlaysForPpRatio = 50;
    private const int MinScoresForAverage = 10;
    private const int MinMapsPerStarRange = 5;

    private record ScoreInfo(string LeaderboardId, float Weight, float Pp, float TopPp, int RankedPlayCount, int Rank);

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating score counts and Megametric");
        var stars = await dbContext.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Stars);
        var scores = await dbContext.Scores
            .Select(s => new ScoreInfo(s.LeaderboardId, s.Weight, s.Pp, s.Player.TopPp, s.Player.RankedPlayCount, s.Player.Rank))
            .ToListAsync();
        var byLeaderboard = scores.ToLookup(s => s.LeaderboardId);

        var updates = stars.Keys.AsParallel().Select(id => Count(id, byLeaderboard[id].ToList())).ToList();
        SetMegametricWorth(updates, stars);
        await dbContext.BulkUpdateAsync(updates, l => new
        {
            l.Count, l.Count80, l.Count95, l.Average, l.Percentile, l.Top250, l.TotalPP, l.PPRatioFiltered, l.PPRatioUnfiltered,
            l.Megametric, l.Megametric40, l.Megametric75, l.Megametric125, l.MegametricWorth,
        });
    }

    private static Leaderboard Count(string id, List<ScoreInfo> scores)
    {
        if (scores.Count == 0) return new Leaderboard { Id = id };

        var withTopPp = scores.Where(s => s.TopPp != 0).ToList();
        var byWeight = withTopPp.OrderByDescending(s => s.Weight).ToList();
        int topThird = (int)(withTopPp.Count * 0.33);
        float lowestTop250Weight = MathF.Pow(ScoresPlayersRefresh.WeightDecay, Top250ProfileSize);

        float PpRatio(IEnumerable<ScoreInfo> of) => of.Select(s => s.Pp / s.TopPp).DefaultIfEmpty().Average();
        float Megametric(int minPlays)
        {
            var top = byWeight.Where(s => s.RankedPlayCount > minPlays).Take(topThird).ToList();
            return top.Count > MinScoresForAverage ? top.Average(s => s.Pp / s.TopPp * s.Weight) : 0;
        }

        float megametric75 = Megametric(75);
        return new Leaderboard
        {
            Id = id,
            Count = scores.Count,
            Count80 = scores.Count(s => s.Weight > 0.8f),
            Count95 = scores.Count(s => s.Weight > 0.95f),
            Average = scores.Average(s => s.Weight),
            Percentile = topThird > MinScoresForAverage ? byWeight.Take(topThird).Average(s => s.Weight) : 0,
            Top250 = scores.Count(s => s.Rank < 250 && s.Weight > lowestTop250Weight),
            TotalPP = scores.Sum(s => s.Pp * s.Weight),
            PPRatioFiltered = PpRatio(withTopPp.Where(s => s.RankedPlayCount >= MinPlaysForPpRatio)),
            PPRatioUnfiltered = PpRatio(withTopPp),
            Megametric = megametric75,
            Megametric40 = Megametric(40),
            Megametric75 = megametric75,
            Megametric125 = Megametric(125),
        };
    }

    // Megametric75 against what maps of the same stars average
    private static void SetMegametricWorth(List<Leaderboard> leaderboards, Dictionary<string, float> stars)
    {
        var compared = leaderboards.Where(l => l.Megametric75 > 0)
            .GroupBy(l => StarRanges.Of(stars[l.Id]))
            .Where(range => range.Count() >= MinMapsPerStarRange)
            .SelectMany(range => range).ToList();
        var points = compared.Select(l => ((double)stars[l.Id], (double)l.Megametric75)).ToList();
        foreach (var leaderboard in compared)
        {
            double reference = WorthMeasure.Reference(points, stars[leaderboard.Id]);
            if (reference > 0) leaderboard.MegametricWorth = (float)(leaderboard.Megametric75 / reference - 1);
        }
    }
}
