using portaBLe.DB;
using portaBLe.Refresh;
using portaBLe.Services;

namespace portaBLe.Commands;

public static class PublishCommands
{
    private const string DumpFile = "dump.zip";

    public static readonly Command[] All =
    {
        new("import", "[nopipeline]", "Makes a new wwwroot/Database.db from wwwroot/dump.zip and rates it (nopipeline: keeps the dump's ratings)", Import),
        new("upload", "[db]", "Uploads a database and its Top Scores cache to S3", Upload),
        new("cache", "[db] [upload]", "Builds a database's Top Scores cache if it's out of date, and uploads it if asked", BuildCache),
    };

    private static async Task Import(CommandArguments args)
    {
        var path = Path.Combine(CommandArguments.WebRoot, Databases.DefaultFile);
        if (File.Exists(path))
        {
            var backup = Path.Combine(CommandArguments.WebRoot, $"Database-{DateTime.Now:yyyyMMddHHmmss}.db");
            File.Move(path, backup);
            Console.WriteLine($"The previous database is now {Path.GetFileName(backup)}");
        }

        using var db = await Databases.CreateAsync(path);
        await DataImporter.Import(Path.Combine(CommandArguments.WebRoot, DumpFile), db);
        if (args.Has("nopipeline")) await RatingPipeline.Rescore(db);
        else await RatingPipeline.Run(db, CommandArguments.WebRoot, reweight: true);
    }

    private static Task Upload(CommandArguments args) => S3Storage.UploadDatabaseAsync(args.DatabasePath, CommandArguments.WebRoot);

    private static async Task BuildCache(CommandArguments args)
    {
        using (var db = await args.OpenReadOnly()) await TopScoresCache.EnsureCurrentAsync(db);
        if (args.Has("upload")) await S3Storage.UploadTopScoresCacheAsync(args.DatabasePath, Path.GetFileName(args.DatabasePath));
    }
}
