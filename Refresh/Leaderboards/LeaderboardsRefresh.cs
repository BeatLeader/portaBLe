namespace portaBLe.Refresh.Leaderboards;

// Everything stored on a leaderboard that comes from its scores
public static class LeaderboardsRefresh
{
    public static async Task Run(AppContext dbContext)
    {
        await ScoreCountsRefresh.Run(dbContext);
        await WorthRefresh.Run(dbContext);
        await TopPlaySharesRefresh.Run(dbContext);
        await BalanceMetricsRefresh.Run(dbContext);
        await EmpiricalStarsRefresh.Run(dbContext);
        await OutliersRefresh.Run(dbContext);
        await TagsRefresh.Run(dbContext);
    }
}
