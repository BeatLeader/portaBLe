using Microsoft.EntityFrameworkCore;
using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// The Leaderboards page's Balance view: how each map's nomod scores compare with those of the maps of its stars, and what a top
// play on it would get
public static class BalanceMetricsRefresh
{
    public const int MinPlays = 50;   // ranked plays of a player who counts
    public const int MinPlayers = 30;   // such players on a map
    public const double StarWindow = 0.5;   // maps this close in stars are compared
    private const int MinNeighbours = 8;
    private const int MinOwnMaps = 5;   // a player's other maps in the window

    // What the scores say about one map
    private class MapScores
    {
        public readonly List<float> Pp = new();   // of every player
        public readonly List<double> Ranks = new();   // of the players who count, like the rest
        public readonly List<double> AccGaps = new();
        public int InTop20, InTop50;
    }

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating balance metrics");
        var maps = await dbContext.Leaderboards.AsNoTracking().Where(l => l.Stars > 0).Select(l => new Leaderboard
        {
            Id = l.Id, Stars = l.Stars, PredictedAcc = l.PredictedAcc, AccRating = l.AccRating, PassRating = l.PassRating, TechRating = l.TechRating, Curve = l.Curve,
        }).ToListAsync();
        var mapIndex = maps.Select((m, i) => (m.Id, i)).ToDictionary(m => m.Id, m => m.i);
        var playerIds = await dbContext.Players.AsNoTracking().OrderByDescending(p => p.Pp).Select(p => p.Id).ToListAsync();
        var ranks = playerIds.Select((id, rank) => (id, rank)).ToDictionary(p => p.id, p => p.rank);
        var scores = await dbContext.Scores.AsNoTracking().Where(s => s.Pp > 0 && s.PlayerId != null)
            .Select(s => new { s.PlayerId, s.LeaderboardId, s.Pp, s.Accuracy, s.Modifiers, s.PassPP, s.TechPP }).ToListAsync();

        var nomodScores = scores.Where(s => s.LeaderboardId != null && mapIndex.ContainsKey(s.LeaderboardId) && RatingMath.IsNomod(s.Modifiers)).ToLookup(s => mapIndex[s.LeaderboardId!]);
        var topPlays = new TopPlayEstimator(maps, Enumerable.Range(0, maps.Count).Select(i => nomodScores[i].Select(s => ((double)(s.PassPP / s.Pp), (double)(s.TechPP / s.Pp))).ToList()).ToList());

        var mapScores = maps.Select(_ => new MapScores()).ToArray();
        foreach (var player in scores.Where(s => ranks.ContainsKey(s.PlayerId)).GroupBy(s => s.PlayerId))
        {
            int rank = ranks[player.Key];
            var plays = player.Where(s => s.LeaderboardId != null && mapIndex.ContainsKey(s.LeaderboardId) && RatingMath.IsNomod(s.Modifiers))
                .Select(s => (Map: mapIndex[s.LeaderboardId!], s.Pp, s.Accuracy)).ToList();
            topPlays.Add(rank, plays);
            foreach (var play in plays) mapScores[play.Map].Pp.Add(play.Pp);

            var allPp = player.Select(s => s.Pp).OrderByDescending(pp => pp).ToList();
            if (allPp.Count < MinPlays) continue;
            foreach (var play in plays)
            {
                var map = mapScores[play.Map];
                map.Ranks.Add(rank);
                if (play.Pp >= allPp[19]) map.InTop20++;
                if (play.Pp >= allPp[49]) map.InTop50++;
            }
            AddAccGaps(mapScores, plays.Where(p => maps[p.Map].PredictedAcc > 0).Select(p => (p.Map, maps[p.Map].Stars, Gap: (double)(p.Accuracy - maps[p.Map].PredictedAcc))).ToList());
        }
        topPlays.Finish();

        // Against the maps within the star window
        var top5 = mapScores.Select(m => m.Pp.OrderByDescending(pp => pp).Take(5).Select(pp => (double)pp).DefaultIfEmpty().Average()).ToArray();
        var medianRank = mapScores.Select(m => Statistics.Median(m.Ranks)).ToArray();
        var compared = Enumerable.Range(0, maps.Count).Where(i => mapScores[i].Ranks.Count >= MinPlayers).ToList();
        var updates = maps.Select((map, i) =>
        {
            var scoresHere = mapScores[i];
            var update = new Leaderboard { Id = map.Id, TopPlayPp = scoresHere.Pp.Count > 0 ? scoresHere.Pp.Max() : null };
            topPlays.Estimate(i, update);
            int players = scoresHere.Ranks.Count;
            if (players < MinPlayers) return update;

            var near = compared.Where(j => Math.Abs(maps[j].Stars - map.Stars) <= StarWindow).ToList();
            var similarCount = near.Where(j => mapScores[j].Pp.Count * 2 >= scoresHere.Pp.Count && mapScores[j].Pp.Count <= scoresHere.Pp.Count * 2).ToList();
            update.Top20Share = (float)scoresHere.InTop20 / players;
            update.Top50Share = (float)scoresHere.InTop50 / players;
            if (similarCount.Count >= MinNeighbours) update.Top5Relative = (float)(top5[i] / Statistics.Median(similarCount.Select(j => top5[j])) - 1);
            if (near.Count >= MinNeighbours) update.PlayersRankRelative = (float)((medianRank[i] + 1) / (Statistics.Median(near.Select(j => medianRank[j])) + 1));
            if (scoresHere.AccGaps.Count >= MinPlayers) update.AccVsPredicted = (float)Statistics.Median(scoresHere.AccGaps);
            return update;
        }).ToList();
        await dbContext.BulkUpdateAsync(updates, l => new
        {
            l.Top20Share, l.Top50Share, l.Top5Relative, l.PlayersRankRelative, l.AccVsPredicted,
            l.TopPlayPp, l.EmulatedTopAcc, l.EmulatedTopPp, l.SpecialistTopAcc, l.SpecialistTopPp,
        });
    }

    // Each of a player's acc - predicted acc, minus their median on their other maps of about the same stars
    private static void AddAccGaps(MapScores[] mapScores, List<(int Map, float Stars, double Gap)> plays)
    {
        plays = plays.OrderBy(p => p.Stars).ToList();
        int first = 0, end = 0;
        for (int i = 0; i < plays.Count; i++)
        {
            while (plays[first].Stars < plays[i].Stars - StarWindow) first++;
            while (end < plays.Count && plays[end].Stars <= plays[i].Stars + StarWindow) end++;
            if (end - first - 1 < MinOwnMaps) continue;
            var others = Enumerable.Range(first, end - first).Where(j => j != i).Select(j => plays[j].Gap);
            mapScores[plays[i].Map].AccGaps.Add(plays[i].Gap - Statistics.Median(others));
        }
    }
}
