using Microsoft.EntityFrameworkCore;
using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// How hard a map is to acc from scores alone: logit(acc) = skill(player) - difficulty(map), fitted in turns. Its empirical stars
// are the median stars of the maps that are about as hard.
public static class EmpiricalStarsRefresh
{
    private const int MaxRank = 20000;
    private const int MinPlayerPlays = 50;
    private const int MinMapPlays = 30;
    private const int Iterations = 25;
    private const double Quantile = 0.75;   // a player's better plays, not their average ones
    private const int Neighbours = 40;   // maps on each side, by difficulty

    private record struct Play(int Player, int Map, double AccLogit);

    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Recalculating empirical stars");
        var maps = await dbContext.Leaderboards.AsNoTracking().Where(l => l.Stars > 0).Select(l => new { l.Id, l.Stars }).ToListAsync();
        var plays = await LoadPlays(dbContext, maps.Select(m => m.Id).ToList());
        var difficulty = Fit(plays, maps.Count);

        var updates = maps.Select(m => new Leaderboard { Id = m.Id }).ToList();
        var ordered = difficulty.Keys.OrderBy(map => difficulty[map]).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            var near = ordered[Math.Max(0, i - Neighbours)..Math.Min(ordered.Length, i + Neighbours + 1)];
            updates[ordered[i]].EmpiricalDifficulty = (float)difficulty[ordered[i]];
            updates[ordered[i]].EmpiricalStars = (float)Statistics.Median(near.Select(map => (double)maps[map].Stars));
        }
        await dbContext.BulkUpdateAsync(updates, l => new { l.EmpiricalDifficulty, l.EmpiricalStars });
    }

    // Plays without modifiers, of players and maps with enough of them
    private static async Task<Play[]> LoadPlays(AppContext dbContext, List<string> mapIds)
    {
        var mapIndex = mapIds.Select((id, i) => (id, i)).ToDictionary(m => m.id, m => m.i);
        var playerIds = await dbContext.Players.AsNoTracking().OrderByDescending(p => p.Pp).Select(p => p.Id).Take(MaxRank).ToListAsync();
        var playerIndex = playerIds.Select((id, i) => (id, i)).ToDictionary(p => p.id, p => p.i);
        var scores = await dbContext.Scores.AsNoTracking().Where(s => s.Pp > 0 && s.Accuracy > 0.5f && s.Accuracy < 1f)
            .Select(s => new { s.PlayerId, s.LeaderboardId, s.Accuracy, s.Modifiers }).ToListAsync();

        var plays = scores
            .Where(s => string.IsNullOrEmpty(s.Modifiers) && s.PlayerId != null && playerIndex.ContainsKey(s.PlayerId) && s.LeaderboardId != null && mapIndex.ContainsKey(s.LeaderboardId))
            .Select(s => new Play(playerIndex[s.PlayerId!], mapIndex[s.LeaderboardId!], Math.Log(s.Accuracy / (1.0 - s.Accuracy)))).ToList();
        var perPlayer = plays.GroupBy(p => p.Player).ToDictionary(g => g.Key, g => g.Count());
        var perMap = plays.GroupBy(p => p.Map).ToDictionary(g => g.Key, g => g.Count());
        return plays.Where(p => perPlayer[p.Player] >= MinPlayerPlays && perMap[p.Map] >= MinMapPlays).ToArray();
    }

    // Each map's difficulty, the median map at 0
    private static Dictionary<int, double> Fit(Play[] plays, int mapCount)
    {
        var byPlayer = plays.GroupBy(p => p.Player).ToDictionary(g => g.Key, g => g.ToArray());
        var byMap = plays.GroupBy(p => p.Map).ToDictionary(g => g.Key, g => g.ToArray());
        var skill = new double[MaxRank];
        var difficulty = new double[mapCount];
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            Parallel.ForEach(byPlayer, player => skill[player.Key] = QuantileOf(player.Value.Select(p => p.AccLogit + difficulty[p.Map]), Quantile));
            Parallel.ForEach(byMap, map => difficulty[map.Key] = QuantileOf(map.Value.Select(p => skill[p.Player] - p.AccLogit), 1 - Quantile));
            double center = Statistics.Median(byMap.Keys.Select(map => difficulty[map]));
            foreach (int map in byMap.Keys) difficulty[map] -= center;
        }
        return byMap.Keys.ToDictionary(map => map, map => difficulty[map]);
    }

    private static double QuantileOf(IEnumerable<double> values, double quantile)
    {
        var sorted = values.ToArray();
        Array.Sort(sorted);
        return sorted[(int)((sorted.Length - 1) * quantile)];
    }
}
