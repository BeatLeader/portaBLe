using portaBLe.Balance.Reweighting;
using portaBLe.Refresh.Leaderboards;
using portaBLe.Services;

namespace portaBLe.Refresh;

// The steps from new ratings to a database ready for the website
public static class RatingPipeline
{
    // Rates every map again and updates everything that follows. reweight: runs the acc reweighter on the new ratings.
    public static async Task Run(AppContext dbContext, string webRootPath, bool reweight, bool quick = false)
    {
        await RatingsRefresh.Rerate(dbContext, keepAccReweight: false);
        if (reweight) await AccReweighter.Run(dbContext, webRootPath);
        await Rescore(dbContext, quick);
    }

    // Runs the Acc AI again on every map (after replacing its model), keeping the Analyzer's stored values, then rescores
    public static async Task RunAccAi(AppContext dbContext)
    {
        await RatingsRefresh.Rerate(dbContext, keepAccReweight: false, accAiOnly: true);
        await Rescore(dbContext);
    }

    // Updates everything computed from the ratings, curves and pp formula: stars, scores, players, leaderboards, statistics,
    // balance goals
    // quick: only what the balance checks read (stars, scores, players, worth, balance goals), for experiments; the website's
    // pages that use the rest (statistics, tags, outliers, empirical stars, top play shares, styles) are left stale
    public static async Task Rescore(AppContext dbContext, bool quick = false)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        if (quick)
        {
            await StarsRefresh.Run(dbContext);
            await ScoresPlayersRefresh.Run(dbContext);
            await WorthRefresh.RunQuick(dbContext);
            await BalanceGoalsRefresh.Run(dbContext);
            Console.WriteLine($"Quick rescore done in {timer.Elapsed:mm\\:ss}");
            return;
        }
        await StarsRefresh.Run(dbContext);
        await ScoresPlayersRefresh.Run(dbContext);
        await LeaderboardsRefresh.Run(dbContext);
        await PlayerStyles.StoreAsync(dbContext);
        await StatsRefresh.Run(dbContext);
        await BalanceGoalsRefresh.Run(dbContext);
        await TopScoresCache.BuildAndSaveAsync(dbContext);
    }
}
