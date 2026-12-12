using portaBLe.DB;
using System.Text.Json;

namespace portaBLe.Services;

// The databases of the website: those listed in wwwroot/databases.json
public class DatabaseService
{
    private const string ConfigFile = "databases.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    private readonly string _webRootPath;
    private volatile DatabasesConfig _config;

    public DatabaseService(IWebHostEnvironment env)
    {
        _webRootPath = env.WebRootPath;
        _config = LoadConfig();
    }

    // Read again every time, in case the file changed
    public List<DatabaseConfig> GetAvailableDatabases()
    {
        _config = LoadConfig();
        return _config.Databases.ToList();
    }

    // Lists a database in databases.json, last
    public void Add(DatabaseConfig database)
    {
        var config = LoadConfig();
        config.Databases.Add(database);
        File.WriteAllText(PathOf(ConfigFile), JsonSerializer.Serialize(config, JsonOptions));
        _config = config;
    }

    public string PathOf(string fileName) => Path.Combine(_webRootPath, fileName);

    public string GetMainDatabaseFileName()
    {
        var config = _config;
        // -1 (or out of range): the last database listed
        int index = config.MainDB >= 0 && config.MainDB < config.Databases.Count ? config.MainDB : config.Databases.Count - 1;
        return config.Databases[index].FileName;
    }

    // The file name when it's a database listed in databases.json and present on disk, else null: a ?db= from an old link
    // or bookmark (database files are renamed each time one is replaced) or one that wasn't downloaded
    public string? Listed(string? fileName) =>
        !string.IsNullOrEmpty(fileName) && _config.Databases.Any(d => d.FileName == fileName) && File.Exists(PathOf(fileName)) ? fileName : null;

    // The database a page shows: the one asked for when it's listed and present, else the main one
    public string ResolveDatabaseFileName(string? requested) => Listed(requested) ?? GetMainDatabaseFileName();

    // Never a file that isn't there: SQLite would create it empty ("no such table" on the page), and the next startup would
    // take it for the downloaded database
    public AppContext CreateContext(string fileName) =>
        Databases.Create($"Data Source={PathOf(ResolveDatabaseFileName(fileName))};Mode=ReadWrite;");

    // Downloads the listed databases that aren't on disk yet, and their Top Scores caches (without one, the website builds it)
    public async Task DownloadMissingAsync()
    {
        foreach (var db in GetAvailableDatabases())
        {
            var path = PathOf(db.FileName);
            if (!File.Exists(path))
            {
                Console.WriteLine($"Downloading {db.Name} ({db.FileName})...");
                Console.WriteLine(await S3Storage.DownloadDatabaseAsync(db.FileName, path) ? $"Downloaded {db.Name}" : $"{db.FileName} isn't on S3");
            }

            var cachePath = TopScoresCache.CachePathOf(path);
            if (!File.Exists(path) || File.Exists(cachePath)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                if (await S3Storage.DownloadTopScoresCacheAsync(db.FileName, cachePath)) Console.WriteLine($"Downloaded the top scores cache of {db.Name}");
            }
            catch (Exception e)
            {
                Console.WriteLine($"No top scores cache downloaded for {db.Name}: {e.Message}");
            }
        }
    }

    // Adds the tables and columns the databases on disk lack
    public async Task UpdateSchemasAsync()
    {
        foreach (var db in GetAvailableDatabases().Where(d => File.Exists(PathOf(d.FileName))))
        {
            try
            {
                await SchemaUpdater.UpdateAsync(db.Name, PathOf(db.FileName));
            }
            catch (Exception e)
            {
                Console.WriteLine($"Error verifying the schema of {db.Name}: {e.Message}");
            }
        }
    }

    private DatabasesConfig LoadConfig()
    {
        var path = PathOf(ConfigFile);
        if (File.Exists(path)) return JsonSerializer.Deserialize<DatabasesConfig>(File.ReadAllText(path), JsonOptions)!;

        // None yet: one listing the default database
        var config = new DatabasesConfig
        {
            Databases = { new DatabaseConfig { Name = "Current Database", FileName = Databases.DefaultFile, Description = "Current production database" } },
        };
        File.WriteAllText(path, JsonSerializer.Serialize(config, JsonOptions));
        return config;
    }
}
