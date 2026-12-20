using beatleader_songrec.Tools;
using portaBLe.DB;
using portaBLe.Research;

namespace portaBLe.Commands;

public static class ResearchCommands
{
    // Next to this repository
    private static readonly string ReplayLabels = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "beatsaber-replays-ai-2", "parity2"));

    public static readonly Command[] All =
    {
        new("paritysample", new[] { Argument.Database }, "Picks the leaderboards paritycheck reads replays of", SampleParity),
        new("paritycheck", new[] { Argument.Database, Argument.Flag("Parity=dp", "Checks the older predictor instead of the model") }, "Compares the Analyzer's parity and swing directions with replays", CheckParity),
        new("fitexport", new[] { Argument.Database, Argument.Choice("data", "swings", "scores", "modifiers", "walls") with { Required = true } }, "The data the rating formulas are fitted on, in wwwroot", ExportFit),
        new("songreceval", new[]
        {
            Argument.Database,
            Argument.Value("players") with { Default = "50" },
            Argument.Value("set") with { Default = "default" },
            Argument.Value("seed") with { Default = "7" },
            Argument.Value("first plays", "Simulates new players who only have this many"),
        }, "Evaluates the song recommendations on plays hidden from them", EvaluateRecommendations),
        new("accaieval", new[] { Argument.Database with { Required = true }, Argument.Value("other dbs", "The databases to compare it with, with the same scores. file.db@nofarm: rated with Farmability.Enabled=false") with { Many = true } }, "Compares the Acc AI of databases: their predicted acc against the acc players get, and the acc reweighter's multipliers", EvaluateAccAi),
        new("accaicheck", new[]
        {
            Argument.Database,
            Argument.Value("csv", "A training's predictions_val_*.csv") with { Required = true },
            Argument.Value("max notes") with { Default = "300" },
            Argument.Value("maps") with { Default = "10" },
        }, "Runs the Acc AI through RatingAPI on the maps of a training's predictions CSV and compares (ACCAI_MODEL picks the .onnx)", CheckAccAi),
        new("songrecbench", new[] { Argument.Database, Argument.Value("players") with { Default = "10" } }, "Times the song recommendations", BenchmarkRecommendations),
    };

    private static async Task SampleParity(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        await ParitySample.Write(db, CommandArguments.WebRoot);
    }

    private static async Task CheckParity(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        await ParityCheck.Run(db, CommandArguments.WebRoot, ReplayLabels);
    }

    private static async Task ExportFit(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        await (args.At(0) switch
        {
            "swings" => RatingFitExport.Run(db, CommandArguments.WebRoot),
            "scores" => RatingFitExport.RunScores(db, CommandArguments.WebRoot),
            "modifiers" => RatingFitExport.RunModifiers(db, CommandArguments.WebRoot),
            "walls" => RatingFitExport.RunWalls(db, CommandArguments.WebRoot),
            _ => throw new ArgumentException("Export what? swings, scores, modifiers or walls"),
        });
    }

    private static async Task EvaluateRecommendations(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        int? firstPlays = args.At(3) is string plays ? int.Parse(plays) : null;
        await RecommendationEvaluation.Run(db, args.IntAt(0, 50), args.At(1) ?? "default", args.IntAt(2, 7), firstPlays);
    }

    private static Task EvaluateAccAi(CommandArguments args) =>
        AccAiEvaluation.Run(CommandArguments.WebRoot, new[] { args.DatabasePath }.Concat(args.Others.Select(Path.GetFullPath)).ToList());

    private static async Task CheckAccAi(CommandArguments args)
    {
        using var db = await args.OpenReadOnly();
        await AccAiCheck.Run(db, Path.GetFullPath(args.At(0)!), args.IntAt(1, 300), args.IntAt(2, 10));
    }

    private static Task BenchmarkRecommendations(CommandArguments args) =>
        RecommendationBenchmark.Run(() => Databases.Create($"Data Source={args.DatabasePath};Mode=ReadOnly;"), args.IntAt(0, 10));
}
