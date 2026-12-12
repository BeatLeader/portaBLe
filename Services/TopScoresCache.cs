using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace portaBLe.Services;

// Keeps every score of the last databases shown in memory and in a file (wwwroot/cache/<db file>.topscores.bin), so the Top
// Scores and graph pages never query the scores table. A missing or outdated file is built in the background while the page says
// so. Files are matched with the database's content rather than its date, so one built locally and uploaded with its database
// still works on the server.
public static class TopScoresCache
{
    private const int MaxInMemory = 2;   // databases
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);   // after a failed build

    public record Result(TopScoresSnapshot? Data, bool Building, string? Error);

    private static readonly ConcurrentDictionary<string, TopScoresSnapshot> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Task> _building = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (string Message, DateTime AtUtc)> _errors = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _buildLock = new();

    public static string DbPathOf(DbContext context) => Path.GetFullPath(context.Database.GetDbConnection().DataSource);

    public static string CachePathOf(string dbPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dbPath)) ?? ".", "cache", Path.GetFileName(dbPath) + ".topscores.bin");

    // Deletes the cache files (wwwroot/cache) of databases that aren't listed (databases.json), and the .tmp files of
    // saves that didn't finish. Database.db's is kept: it's the database the pipeline works on. Called at startup,
    // before anything builds a cache.
    public static void DeleteUnlisted(string webRootPath, IEnumerable<string> dbFileNames)
    {
        var dir = Path.Combine(webRootPath, "cache");
        if (!Directory.Exists(dir)) return;
        var keep = new HashSet<string>(dbFileNames.Append("Database.db").Select(f => f + ".topscores.bin"), StringComparer.OrdinalIgnoreCase);
        var stale = Directory.GetFiles(dir, "*.topscores.bin").Where(f => !keep.Contains(Path.GetFileName(f)))
            .Concat(Directory.GetFiles(dir, "*.topscores.bin.tmp"));
        foreach (var file in stale)
        {
            try
            {
                File.Delete(file);
                Console.WriteLine($"Top scores cache: deleted {Path.GetFileName(file)} (not in databases.json)");
            }
            catch (Exception e)
            {
                Console.WriteLine($"Top scores cache: couldn't delete {Path.GetFileName(file)}: {e.Message}");
            }
        }
    }

    private static (long, long) FileStampOf(string dbPath)
    {
        var info = new FileInfo(dbPath);
        if (!info.Exists) return (0, 0);
        long ticks = info.LastWriteTimeUtc.Ticks;
        var wal = new FileInfo(dbPath + "-wal");
        if (wal.Exists && wal.Length > 0) ticks = Math.Max(ticks, wal.LastWriteTimeUtc.Ticks);
        return (ticks, info.Length);
    }

    public static bool IsBuilding(string dbPath) => _building.TryGetValue(dbPath, out var task) && !task.IsCompleted;

    // For the page: the scores when they're in memory or in an up-to-date file (about a second to load). Otherwise starts
    // building them in the background and returns what's in memory (an older version, or null) with Building = true.
    public static async Task<Result> TryGetAsync(Func<DbContext> contextFactory)
    {
        string dbPath;
        using (var c = contextFactory()) dbPath = DbPathOf(c);
        var fileStamp = FileStampOf(dbPath);

        _loaded.TryGetValue(dbPath, out var current);
        if (current != null && current.FileStamp == fileStamp) return new Result(current, IsBuilding(dbPath), null);
        if (IsBuilding(dbPath)) return new Result(current, true, null);

        var gate = _locks.GetOrAdd(dbPath, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            _loaded.TryGetValue(dbPath, out current);
            if (current != null && current.FileStamp == fileStamp) return new Result(current, IsBuilding(dbPath), null);

            // The database file changed on disk (or first use): compare its content with what's in memory, then the file
            string content;
            using (var c = contextFactory()) content = await TopScoresReader.ContentStampAsync(c);
            if (current != null && current.ContentStamp == content)
            {
                current.FileStamp = fileStamp;
                return new Result(current, IsBuilding(dbPath), null);
            }

            var fromFile = TopScoresFile.TryRead(CachePathOf(dbPath), content);
            if (fromFile != null)
            {
                Keep(fromFile, dbPath, fileStamp);
                return new Result(fromFile, false, null);
            }

            // After a failed build, retry 10 minutes later instead of on every visit
            if (_errors.TryGetValue(dbPath, out var error) && DateTime.UtcNow - error.AtUtc < RetryAfter)
                return new Result(current, false, error.Message);
            StartBuild(contextFactory, dbPath);
            return new Result(current, true, null);
        }
        finally
        {
            gate.Release();
        }
    }

    // Builds in the background (does nothing when a build of this database is already running)
    private static void StartBuild(Func<DbContext> contextFactory, string? dbPath = null)
    {
        if (dbPath == null) using (var c = contextFactory()) dbPath = DbPathOf(c);
        lock (_buildLock)
        {
            if (IsBuilding(dbPath)) return;
            _errors.TryRemove(dbPath, out _);
            string path = dbPath;
            _building[path] = Task.Run(async () =>
            {
                try
                {
                    using var context = contextFactory();
                    await BuildAndSaveAsync(context);
                }
                catch (Exception e)
                {
                    _errors[path] = (e.Message, DateTime.UtcNow);
                    Console.WriteLine($"Top scores cache: build failed for {Path.GetFileName(path)}: {e}");
                }
            });
        }
    }

    // Makes a database's cache file match it, building it when it's missing or for another version of the database (true:
    // built). Run before uploading: the server rejects a cache that doesn't match the database next to it and rebuilds it
    // on the first visit after the deploy.
    public static async Task<bool> EnsureCurrentAsync(DbContext context)
    {
        string content = await TopScoresReader.ContentStampAsync(context);
        if (TopScoresFile.StampOf(CachePathOf(DbPathOf(context))) == content) return false;
        Console.WriteLine($"Top scores cache: {Path.GetFileName(DbPathOf(context))}'s is missing or for another version, building it");
        await BuildAndSaveAsync(context);
        return true;
    }

    // Builds from the database, saves the file and keeps it in memory
    public static async Task<TopScoresSnapshot> BuildAndSaveAsync(DbContext context)
    {
        string dbPath = DbPathOf(context);
        var fileStamp = FileStampOf(dbPath);
        string content = await TopScoresReader.ContentStampAsync(context);
        var snapshot = await TopScoresReader.ReadAsync(context, dbPath);
        snapshot.ContentStamp = content;
        string cachePath = CachePathOf(dbPath);
        try
        {
            TopScoresFile.Write(cachePath, snapshot);
            Console.WriteLine($"Top scores cache: saved {cachePath} ({new FileInfo(cachePath).Length / 1e6:F1} MB)");
        }
        catch (Exception e)
        {
            Console.WriteLine($"Top scores cache: could not write {cachePath}: {e.Message}");
        }
        snapshot.ComputeDerived();
        Keep(snapshot, dbPath, fileStamp);
        return snapshot;
    }

    private static void Keep(TopScoresSnapshot snapshot, string dbPath, (long, long) fileStamp)
    {
        snapshot.DbPath = dbPath;
        snapshot.FileStamp = fileStamp;
        foreach (var key in _loaded.Keys.Where(k => !k.Equals(dbPath, StringComparison.OrdinalIgnoreCase)).Skip(MaxInMemory - 1).ToList())
            _loaded.TryRemove(key, out _);
        _loaded[dbPath] = snapshot;
    }
}
