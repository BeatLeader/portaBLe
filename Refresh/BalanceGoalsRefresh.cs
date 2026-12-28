using Microsoft.EntityFrameworkCore;
using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh;

// The Balance Goals page's report (Balance.BalanceGoals) of a database, from its stored scores
public static class BalanceGoalsRefresh
{
    public static async Task Run(AppContext dbContext)
    {
        Console.WriteLine("Computing the balance goals");
        var report = await Compute(dbContext);
        await dbContext.BalanceGoalsReports.ExecuteDeleteAsync();
        dbContext.BalanceGoalsReports.Add(new BalanceGoalsReport { Json = BalanceGoals.Serialize(report) });
        await dbContext.SaveChangesAsync();
    }

    public static async Task<BalanceGoals.Report> Compute(AppContext dbContext)
    {
        var maps = await dbContext.Leaderboards.AsNoTracking()
            .Select(l => new BalanceGoals.MapInput(l.Id, l.Name, l.DifficultyName, l.Stars, l.PeakEbpm)).ToListAsync();
        var index = maps.Select((m, i) => (m.Id, i)).ToDictionary(p => p.Id, p => p.i);
        var rows = await dbContext.Scores.AsNoTracking().Where(s => s.Pp > 0)
            .Select(s => new { s.PlayerId, s.LeaderboardId, s.Pp, s.AccPP, s.TechPP, s.PassPP, s.Accuracy, s.Modifiers }).ToListAsync();
        var scores = rows.Where(s => index.ContainsKey(s.LeaderboardId))
            .Select(s => new BalanceGoals.ScoreInput(s.PlayerId, index[s.LeaderboardId], s.Pp, s.AccPP, s.TechPP, s.PassPP, s.Accuracy,
                string.IsNullOrEmpty(s.Modifiers))).ToList();
        var ranks = await dbContext.Players.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Rank);
        return BalanceGoals.Compute(maps, scores, ranks);
    }

    // The stored report, null when the database has none (computed before this existed)
    public static async Task<BalanceGoals.Report?> Load(AppContext dbContext)
    {
        try
        {
            var row = await dbContext.BalanceGoalsReports.AsNoTracking().FirstOrDefaultAsync();
            return BalanceGoals.Deserialize(row?.Json);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return null;
        }
    }
}
