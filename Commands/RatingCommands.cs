using portaBLe.Balance;
using portaBLe.Balance.Reweighting;
using portaBLe.Refresh;

namespace portaBLe.Commands;

// Commands that change a database's ratings
public static class RatingCommands
{
    private static readonly Argument Quick = Argument.Flag("quick", "Rescores only what the balance checks read: stars, scores, players, worth, balance goals");

    public static readonly Command[] All =
    {
        new("pipeline", new[] { Argument.Database }, "Rates every map again, reweights acc, rescores and runs the balance tuner", Pipeline) { ChangesDatabase = true },
        new("rerate", new[] { Argument.Database, Quick }, "Rates every map again, without acc multipliers, and rescores", Rerate) { ChangesDatabase = true },
        new("reaccai", new[] { Argument.Database }, "Runs the Acc AI again on every map, keeping the Analyzer's pass, tech and statistics, without acc multipliers, and rescores", RerateAccAi) { ChangesDatabase = true },
        new("accreweight", new[] { Argument.Database, Argument.Flag("rescore", "Rescores after it, or the scores keep their old pp") }, "Runs the acc reweighter (docs/acc-reweighter.md), and rescores if asked", Reweight) { ChangesDatabase = true },
        new("rescore", new[] { Argument.Database, Quick }, "Updates stars, scores, players and leaderboards, after a pp formula change", Rescore) { ChangesDatabase = true },
        new("recurve", new[] { Argument.Database, Quick }, "Builds the acc curves again, after a change to them, and rescores", Recurve) { ChangesDatabase = true },
        new("reacc", new[] { Argument.Database, Quick }, "Computes the acc ratings again from the predicted acc, without acc multipliers, and rescores", RebuildAcc) { ChangesDatabase = true },
    };

    private static async Task Pipeline(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingPipeline.Run(db, CommandArguments.WebRoot, reweight: true);
        await BalanceTuner.Run(db, CommandArguments.WebRoot);
    }

    private static async Task Rerate(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingPipeline.Run(db, CommandArguments.WebRoot, reweight: false, quick: args.Has("quick"));
    }

    private static async Task RerateAccAi(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingPipeline.RunAccAi(db);
    }

    private static async Task Reweight(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await AccReweighter.Run(db, CommandArguments.WebRoot);
        if (args.Has("rescore")) await RatingPipeline.Rescore(db);
    }

    private static async Task Rescore(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingPipeline.Rescore(db, args.Has("quick"));
    }

    private static async Task Recurve(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await CurvesRefresh.Regenerate(db);
        await RatingPipeline.Rescore(db, args.Has("quick"));
    }

    private static async Task RebuildAcc(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingsRefresh.RebuildAccRatings(db);
        // The stored curves don't follow a curve setting by themselves
        if (args.Settings.Any(s => s.StartsWith("Curve."))) await CurvesRefresh.Regenerate(db);
        await RatingPipeline.Rescore(db, args.Has("quick"));
    }
}
