using Microsoft.EntityFrameworkCore;

namespace portaBLe.DB;

// Opens database files
public static class Databases
{
    // The default database, in wwwroot
    public const string DefaultFile = "Database.db";

    // To read and write, with every table and column of the models (older databases lack the newer ones)
    public static async Task<AppContext> OpenAsync(string path)
    {
        path = ExistingFile(path);
        await SchemaUpdater.UpdateAsync(Path.GetFileName(path), path);
        return Create($"Data Source={path};");
    }

    // To read only. upToDate: the file's missing tables and columns are added first, as queries of whole entities need them all.
    public static async Task<AppContext> OpenReadOnlyAsync(string path, bool upToDate = true)
    {
        path = ExistingFile(path);
        if (upToDate) await SchemaUpdater.UpdateAsync(Path.GetFileName(path), path);
        return Create($"Data Source={path};Mode=ReadOnly;");
    }

    // A new, empty database
    public static async Task<AppContext> CreateAsync(string path)
    {
        path = Path.GetFullPath(path);
        using (var context = Create($"Data Source={path};")) await context.Database.MigrateAsync();
        return await OpenAsync(path);
    }

    internal static AppContext Create(string connectionString) =>
        new(new DbContextOptionsBuilder<AppContext>().UseSqlite(connectionString).Options);

    // SQLite creates a missing file empty instead of failing
    private static string ExistingFile(string path)
    {
        path = Path.GetFullPath(path);
        return File.Exists(path) ? path : throw new FileNotFoundException($"No database at {path}");
    }
}
