using portaBLe.Refresh;
using portaBLe.Refresh.Leaderboards;
using portaBLe.Services;

namespace portaBLe.Commands;

// Commands that update one part of a database, for the ones built before it existed
public static class StoredDataCommands
{
    public static readonly Command[] All =
    {
        new("mapstats", new[] { Argument.Database }, "The Analyzer's map statistics and the tags", On(RatingsRefresh.StoreMapStatistics)) { ChangesDatabase = true },
        new("manualtags", new[] { Argument.Database }, "The map types tagged by hand on BeatLeader, from RatingAPI/Training/labeled_maps.csv", On(ManualTagsImport.Run)) { ChangesDatabase = true },
        new("njs", new[] { Argument.Database }, "The note jump speeds, from Info.dat", On(RatingsRefresh.StoreNjs)) { ChangesDatabase = true },
        new("notecounts", new[] { Argument.Database }, "The note counts and the time between the first and last note", On(CurvesRefresh.StoreNoteCounts)) { ChangesDatabase = true },
        new("leaderboards", new[] { Argument.Database }, "Everything on the leaderboards that comes from their scores", On(LeaderboardsRefresh.Run)) { ChangesDatabase = true },
        new("worth", new[] { Argument.Database }, "The maps' worth (docs/worth.md)", On(WorthRefresh.Run)) { ChangesDatabase = true },
        new("balancemetrics", new[] { Argument.Database }, "The Balance view of the Leaderboards page and the empirical stars", On(StoreBalanceMetrics)) { ChangesDatabase = true },
        new("styles", new[] { Argument.Database }, "The players' styles", On(PlayerStyles.StoreAsync)) { ChangesDatabase = true },
        new("stats", new[] { Argument.Database }, "The statistics of the Database Metrics page", On(StatsRefresh.Run)) { ChangesDatabase = true },
        new("goals", new[] { Argument.Database }, "The checks of the Balance Goals page (docs/balance-goals.md)", On(BalanceGoalsRefresh.Run)) { ChangesDatabase = true },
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
