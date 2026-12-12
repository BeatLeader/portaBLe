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
        new("paritysample", "[db]", "Picks the leaderboards paritycheck reads replays of", SampleParity),
        new("paritycheck", "[db] [Parity=dp]", "Compares the Analyzer's parity and swing directions with replays", CheckParity),
        new("fitexport", "[db] <swings|scores|modifiers|walls>", "The data the rating formulas are fitted on, in wwwroot", ExportFit),
        new("songreceval", "[db] [players] [set] [seed] [first plays]", "Evaluates the song recommendations on plays hidden from them", EvaluateRecommendations),
        new("songrecbench", "[db] [players]", "Times the song recommendations", BenchmarkRecommendations),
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

    private static Task BenchmarkRecommendations(CommandArguments args) =>
        RecommendationBenchmark.Run(() => Databases.Create($"Data Source={args.DatabasePath};Mode=ReadOnly;"), args.IntAt(0, 10));
}
