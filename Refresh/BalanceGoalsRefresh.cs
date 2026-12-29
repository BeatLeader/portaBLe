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
        rows.Clear();

        // Every score again in memory, for the top players' simulated scores on the hardest maps and the curve check (goal 5),
        // which fits worth by rank range
        var data = await ScoreSet.LoadWithStars(dbContext);
        var evaluation = Evaluation.Of(data);
        var simulation = ScoreSimulation.Run(data, evaluation);
        var simulated = simulation.Scores.Where(s => index.ContainsKey(data.Maps[s.Map].Leaderboard.Id))
            .Select(s => new BalanceGoals.ScoreInput(data.PlayerIds[s.Player], index[data.Maps[s.Map].Leaderboard.Id], s.Pp, 0, 0, 0, s.Accuracy, true))
            .ToList();
        Console.WriteLine($"Simulated scores: {simulation.Trends.Count} stable top players on {simulation.Simulated.Count(x => x)} maps");

        var report = BalanceGoals.Compute(maps, scores, ranks, simulated);
        var curve = CurveCheck.Compute(data, evaluation, BalanceGoals.KindIds(maps, scores), simulation);
        var elite = EliteCheck.Compute(data, evaluation);
        var speed = SpeedCheck.Compute(data, evaluation);
        return report with { Curve = curve, Elite = elite, Speed = speed };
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
