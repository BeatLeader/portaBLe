using portaBLe.Balance;
using portaBLe.Research;

namespace portaBLe.Commands;

public static class BalanceCommands
{
    private static readonly double[] DefaultNoiseQuantiles = { 0, 0.75 };

    public static readonly Command[] All =
    {
        new("balancetune", new[] { Argument.Database, Argument.Choice("only", "constants", "formula") }, "Fits the rating constants and the pp formula, for the Balance Tuning page", Tune),
        new("worthspread", new[] { Argument.Database }, "How uneven the maps' worth is, by stars and kind of map", PrintSpread),
        new("worthnoise", new[] { Argument.Database, Argument.Value("quantile", "0 (mean) and 0.75 by default") with { Many = true } }, "The measurement noise of the worth, for the acc reweighter's settings", PrintNoise),
        new("compare", new[] { Argument.Database with { Required = true }, Argument.Database with { Name = "other db", Required = true } }, "The maps and top players of two databases side by side, in wwwroot/model-comparison.json", Compare),
    };

    private static async Task Tune(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        if (!args.Has("formula")) await BalanceTuner.Run(db, CommandArguments.WebRoot);
        if (!args.Has("constants")) await PpFormulaSweep.Run(db, CommandArguments.WebRoot);
    }

    private static async Task PrintSpread(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        await WorthReports.PrintSpread(db);
    }

    private static async Task PrintNoise(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        var quantiles = args.Numbers().Select(q => (double)q).ToArray();
        await WorthReports.PrintNoise(db, quantiles.Length > 0 ? quantiles : DefaultNoiseQuantiles);
    }

    private static Task Compare(CommandArguments args)
    {
        var otherDatabase = args.At(0) ?? throw new ArgumentException("Which databases? compare <db> <other db>");
        return ModelComparisonExport.Run(CommandArguments.WebRoot, args.DatabasePath, Path.GetFullPath(otherDatabase));
    }
}
