using portaBLe.Balance;
using portaBLe.Balance.Reweighting;
using portaBLe.Refresh;

namespace portaBLe.Commands;

// Commands that change a database's ratings
public static class RatingCommands
{
    public static readonly Command[] All =
    {
        new("pipeline", "[db]", "Rates every map again, reweights acc, rescores and runs the balance tuner", Pipeline),
        new("rerate", "[db]", "Rates every map again, without acc multipliers, and rescores", Rerate),
        new("accreweight", "[db] [rescore]", "Runs the acc reweighter (docs/acc-reweighter.md), and rescores if asked", Reweight),
        new("rescore", "[db]", "Updates stars, scores, players and leaderboards, after a pp formula change", Rescore),
        new("recurve", "[db]", "Builds the acc curves again, after a change to them, and rescores", Recurve),
        new("reacc", "[db]", "Computes the acc ratings again from the predicted acc, without acc multipliers, and rescores", RebuildAcc),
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
        await RatingPipeline.Run(db, CommandArguments.WebRoot, reweight: false);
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
        await RatingPipeline.Rescore(db);
    }

    private static async Task Recurve(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await CurvesRefresh.Regenerate(db);
        await RatingPipeline.Rescore(db);
    }

    private static async Task RebuildAcc(CommandArguments args)
    {
        using var db = await args.OpenDatabase();
        await RatingsRefresh.RebuildAccRatings(db);
        // The stored curves don't follow a curve setting by themselves
        if (args.Settings.Any(s => s.StartsWith("Curve."))) await CurvesRefresh.Regenerate(db);
        await RatingPipeline.Rescore(db);
    }
}
