using portaBLe.Refresh;
using portaBLe.Refresh.Leaderboards;
using portaBLe.Services;

namespace portaBLe.Commands;

// Commands that update one part of a database, for the ones built before it existed
public static class StoredDataCommands
{
    public static readonly Command[] All =
    {
        new("mapstats", "[db]", "The Analyzer's map statistics and the tags", On(RatingsRefresh.StoreMapStatistics)),
        new("njs", "[db]", "The note jump speeds, from Info.dat", On(RatingsRefresh.StoreNjs)),
        new("notecounts", "[db]", "The note counts and the time between the first and last note", On(CurvesRefresh.StoreNoteCounts)),
        new("leaderboards", "[db]", "Everything on the leaderboards that comes from their scores", On(LeaderboardsRefresh.Run)),
        new("worth", "[db]", "The maps' worth (docs/worth.md)", On(WorthRefresh.Run)),
        new("balancemetrics", "[db]", "The Balance view of the Leaderboards page and the empirical stars", On(StoreBalanceMetrics)),
        new("styles", "[db]", "The players' styles", On(PlayerStyles.StoreAsync)),
        new("stats", "[db]", "The statistics of the Database Metrics page", On(StatsRefresh.Run)),
    };

    private static Func<CommandArguments, Task> On(Func<AppContext, Task> refresh) => async args =>
    {
        using var db = await args.OpenDatabase();
        await refresh(db);
    };

    private static async Task StoreBalanceMetrics(AppContext db)
    {
        await BalanceMetricsRefresh.Run(db);
        await EmpiricalStarsRefresh.Run(db);
    }
}
