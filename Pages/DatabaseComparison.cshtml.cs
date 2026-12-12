using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Services;
using System.Text;
using System.Text.Json;

namespace portaBLe.Pages;

// Two databases side by side: the main one ("current") and the one it's compared with. Differences are comparison - current,
// except ranks (current - comparison: positive = a better rank in the comparison).
public class DatabaseComparisonModel : PageModel
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly DatabaseService _dbService;

    public DatabaseComparisonModel(DatabaseService dbService)
    {
        _dbService = dbService;
    }

    public string CurrentJsonData { get; set; } = "[]";
    public string ComparisonJsonData { get; set; } = "[]";
    public ComparisonStats Stats { get; set; } = new();
    public List<DatabaseConfig> AvailableDatabases { get; set; } = new();
    public string SelectedMainDb { get; set; } = "";
    public string SelectedComparisonDb { get; set; } = "";

    private sealed record Pair(AppContext Current, AppContext Comparison) : IDisposable
    {
        public void Dispose()
        {
            Current.Dispose();
            Comparison.Dispose();
        }
    }

    // Unlisted or missing: the main database, and the first other one to compare with
    private Pair OpenPair(string? mainDb, string? comparisonDb)
    {
        AvailableDatabases = _dbService.GetAvailableDatabases();
        SelectedMainDb = _dbService.Listed(mainDb) ?? _dbService.GetMainDatabaseFileName();
        SelectedComparisonDb = _dbService.Listed(comparisonDb)
            ?? AvailableDatabases.FirstOrDefault(db => db.FileName != SelectedMainDb)?.FileName
            ?? SelectedMainDb;
        return new Pair(_dbService.CreateContext(SelectedMainDb), _dbService.CreateContext(SelectedComparisonDb));
    }

    public async Task OnGetAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        Stats = new ComparisonStats
        {
            CurrentPlayerCount = await db.Current.Players.CountAsync(),
            ComparisonPlayerCount = await db.Comparison.Players.CountAsync(),
            CurrentScoreCount = await db.Current.Scores.CountAsync(),
            ComparisonScoreCount = await db.Comparison.Scores.CountAsync(),
        };
        Stats.PlayerCountDiff = Stats.CurrentPlayerCount - Stats.ComparisonPlayerCount;
        Stats.ScoreCountDiff = Stats.CurrentScoreCount - Stats.ComparisonScoreCount;

        CurrentJsonData = JsonSerializer.Serialize(await Top100(db.Current), _jsonOptions);
        ComparisonJsonData = JsonSerializer.Serialize(await Top100(db.Comparison), _jsonOptions);
    }

    public async Task<IActionResult> OnGetPlayerComparisonAsync(string playerId, string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var currentPlayer = await db.Current.Players.FirstOrDefaultAsync(p => p.Id == playerId);
        var comparisonPlayer = await db.Comparison.Players.FirstOrDefaultAsync(p => p.Id == playerId);
        if (currentPlayer == null && comparisonPlayer == null)
        {
            return new JsonResult(new { error = "Player not found in either database" });
        }

        return new JsonResult(new
        {
            currentPlayer = currentPlayer == null ? null : ToData(currentPlayer),
            comparisonPlayer = comparisonPlayer == null ? null : ToData(comparisonPlayer),
            currentScores = currentPlayer == null ? new() : await TopScores(db.Current, playerId),
            comparisonScores = comparisonPlayer == null ? new() : await TopScores(db.Comparison, playerId),
        });
    }

    public async Task<IActionResult> OnGetAllPlayersComparisonAsync(string? mainDb = null, string? comparisonDb = null, int rankLimit = 1000)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var comparisonPlayers = await RankedPlayers(db.Comparison).Where(p => p.Rank <= rankLimit).ToListAsync();
        var currentPlayers = await RankedPlayers(db.Current).ToDictionaryAsync(p => p.Id);

        return new JsonResult(comparisonPlayers.Select(comparison =>
        {
            var current = currentPlayers.GetValueOrDefault(comparison.Id);
            return new PlayerComparisonResult
            {
                Id = comparison.Id,
                Name = comparison.Name,
                CurrentRank = current?.Rank ?? 0,
                ComparisonRank = comparison.Rank,
                RankDiff = current != null ? current.Rank - comparison.Rank : 0,
                CurrentPp = current?.Pp ?? 0,
                ComparisonPp = comparison.Pp,
                PpDiff = current != null ? comparison.Pp - current.Pp : 0,
                AccPpDiff = current != null ? comparison.AccPp - current.AccPp : 0,
                TechPpDiff = current != null ? comparison.TechPp - current.TechPp : 0,
                PassPpDiff = current != null ? comparison.PassPp - current.PassPp : 0,
            };
        }).ToList());
    }

    public async Task<IActionResult> OnGetAllMapsComparisonAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var currentMaps = await db.Current.Leaderboards.AsNoTracking().ToListAsync();
        var comparisonMaps = await db.Comparison.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id);

        return new JsonResult(currentMaps.Select(current =>
        {
            var comparison = comparisonMaps.GetValueOrDefault(current.Id);
            return new MapComparisonResult
            {
                Id = current.Id,
                Name = current.Name,
                ModeName = current.ModeName,
                DifficultyName = current.DifficultyName,
                CurrentStars = Finite(current.Stars),
                ComparisonStars = Finite(comparison?.Stars ?? 0),
                StarsDiff = comparison != null ? Finite(comparison.Stars - current.Stars) : 0,
                CurrentAccRating = Finite(current.AccRating),
                ComparisonAccRating = Finite(comparison?.AccRating ?? 0),
                AccRatingDiff = comparison != null ? Finite(comparison.AccRating - current.AccRating) : 0,
                CurrentPassRating = Finite(current.PassRating),
                ComparisonPassRating = Finite(comparison?.PassRating ?? 0),
                PassRatingDiff = comparison != null ? Finite(comparison.PassRating - current.PassRating) : 0,
                CurrentTechRating = Finite(current.TechRating),
                ComparisonTechRating = Finite(comparison?.TechRating ?? 0),
                TechRatingDiff = comparison != null ? Finite(comparison.TechRating - current.TechRating) : 0,
            };
        }).ToList());
    }

    public async Task<IActionResult> OnGetMegametricsComparisonAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        return new JsonResult(await CompareMegametrics(db));
    }

    public async Task<IActionResult> OnGetExportPlayersCsvAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var currentPlayers = await RankedPlayers(db.Current).ToDictionaryAsync(p => p.Id);

        var csv = new StringBuilder();
        csv.AppendLine("Name,Rank Difference,PP Difference,AccPP Difference,TechPP Difference,PassPP Difference");
        foreach (var comparison in await RankedPlayers(db.Comparison).ToListAsync())
        {
            if (!currentPlayers.TryGetValue(comparison.Id, out var current)) continue;
            csv.AppendLine($"\"{comparison.Name}\",{current.Rank - comparison.Rank},{comparison.Pp - current.Pp:F2},{comparison.AccPp - current.AccPp:F2},{comparison.TechPp - current.TechPp:F2},{comparison.PassPp - current.PassPp:F2}");
        }
        return Csv(csv, "players");
    }

    public async Task<IActionResult> OnGetExportMapsCsvAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var comparisonMaps = await db.Comparison.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id);

        var csv = new StringBuilder();
        csv.AppendLine("Name,Difficulty,Star Rating Difference,Acc Rating Difference,Pass Rating Difference,Tech Rating Difference,Current Star Rating,Comparison Star Rating");
        foreach (var current in await db.Current.Leaderboards.AsNoTracking().ToListAsync())
        {
            if (!comparisonMaps.TryGetValue(current.Id, out var comparison)) continue;
            csv.AppendLine($"\"{current.Name}\",\"{current.DifficultyName}\",{comparison.Stars - current.Stars:F2},{comparison.AccRating - current.AccRating:F2},{comparison.PassRating - current.PassRating:F2},{comparison.TechRating - current.TechRating:F2},{current.Stars:F2},{comparison.Stars:F2}");
        }
        return Csv(csv, "maps");
    }

    public async Task<IActionResult> OnGetExportMegametricsCsvAsync(string? mainDb = null, string? comparisonDb = null)
    {
        using var db = OpenPair(mainDb, comparisonDb);
        var csv = new StringBuilder();
        csv.AppendLine("Name,Mode,Difficulty,Megametric125 Diff,Megametric75 Diff,Megametric40 Diff,Outlier Count Diff,Main Outlier %,Comparison Outlier %,Main Megametric125,Comparison Megametric125");
        foreach (var m in await CompareMegametrics(db))
        {
            csv.AppendLine($"\"{m.Name}\",\"{m.ModeName}\",\"{m.DifficultyName}\",{m.Megametric125Diff:F4},{m.Megametric75Diff:F4},{m.Megametric40Diff:F4},{m.OutlierCountDiff},"
                + $"{m.CurrentOutlierPercentage:F2},{m.ComparisonOutlierPercentage:F2},{m.CurrentMegametric125:F4},{m.ComparisonMegametric125:F4}");
        }
        return Csv(csv, "megametrics");
    }

    // The maps with a Megametric125 over 0.5 in either database
    private static async Task<List<MegametricComparisonResult>> CompareMegametrics(Pair db)
    {
        var currentMaps = await db.Current.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id);
        var comparisonMaps = await db.Comparison.Leaderboards.AsNoTracking().ToDictionaryAsync(l => l.Id);

        return currentMaps.Keys.Union(comparisonMaps.Keys)
            .Select(id => (Id: id, Current: currentMaps.GetValueOrDefault(id), Comparison: comparisonMaps.GetValueOrDefault(id)))
            .Where(m => m.Current?.Megametric125 > 0.5f || m.Comparison?.Megametric125 > 0.5f)
            .Select(m => new MegametricComparisonResult
            {
                Id = m.Id,
                Name = m.Current?.Name ?? m.Comparison?.Name ?? "",
                ModeName = m.Current?.ModeName ?? m.Comparison?.ModeName ?? "",
                DifficultyName = m.Current?.DifficultyName ?? m.Comparison?.DifficultyName ?? "",
                CurrentMegametric125 = m.Current?.Megametric125 ?? 0,
                ComparisonMegametric125 = m.Comparison?.Megametric125 ?? 0,
                Megametric125Diff = (m.Comparison?.Megametric125 ?? 0) - (m.Current?.Megametric125 ?? 0),
                CurrentMegametric75 = m.Current?.Megametric75 ?? 0,
                ComparisonMegametric75 = m.Comparison?.Megametric75 ?? 0,
                Megametric75Diff = (m.Comparison?.Megametric75 ?? 0) - (m.Current?.Megametric75 ?? 0),
                CurrentMegametric40 = m.Current?.Megametric40 ?? 0,
                ComparisonMegametric40 = m.Comparison?.Megametric40 ?? 0,
                Megametric40Diff = (m.Comparison?.Megametric40 ?? 0) - (m.Current?.Megametric40 ?? 0),
                CurrentOutlierCount = m.Current?.OutlierCount ?? 0,
                ComparisonOutlierCount = m.Comparison?.OutlierCount ?? 0,
                OutlierCountDiff = (m.Comparison?.OutlierCount ?? 0) - (m.Current?.OutlierCount ?? 0),
                CurrentOutlierPercentage = OutlierPercentage(m.Current),
                ComparisonOutlierPercentage = OutlierPercentage(m.Comparison),
            })
            .ToList();
    }

    private static float OutlierPercentage(Leaderboard? map) => map?.Count > 0 ? map.OutlierCount / (float)map.Count * 100f : 0;

    private static IQueryable<Player> RankedPlayers(AppContext db) => db.Players.AsNoTracking().Where(p => p.Rank != 0).OrderBy(p => p.Rank);

    private static async Task<List<PlayerComparisonData>> Top100(AppContext db) =>
        (await RankedPlayers(db).Take(100).ToListAsync()).Select(ToData).ToList();

    private static PlayerComparisonData ToData(Player p) => new()
    {
        Id = p.Id, Name = p.Name, Rank = p.Rank, Pp = p.Pp, AccPp = p.AccPp, TechPp = p.TechPp, PassPp = p.PassPp,
    };

    private static Task<List<ScoreComparisonData>> TopScores(AppContext db, string playerId) => db.Scores
        .Where(s => s.PlayerId == playerId)
        .OrderByDescending(s => s.Pp)
        .Take(200)
        .Select(s => new ScoreComparisonData
        {
            Id = s.Id, LeaderboardId = s.LeaderboardId, Pp = s.Pp, AccPP = s.AccPP, TechPP = s.TechPP, PassPP = s.PassPP, Accuracy = s.Accuracy, Weight = s.Weight,
        })
        .ToListAsync();

    private FileContentResult Csv(StringBuilder csv, string name) =>
        File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", $"{name}_comparison_{SelectedMainDb}_vs_{SelectedComparisonDb}.csv");

    // NaN or infinite ratings (e.g. a map whose rating failed) can't be written as JSON and would fail the whole table
    private static float Finite(float value) => float.IsFinite(value) ? value : 0;

    public class PlayerComparisonData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Rank { get; set; }
        public float Pp { get; set; }
        public float AccPp { get; set; }
        public float TechPp { get; set; }
        public float PassPp { get; set; }
    }

    public class ScoreComparisonData
    {
        public int Id { get; set; }
        public string LeaderboardId { get; set; }
        public float Pp { get; set; }
        public float AccPP { get; set; }
        public float TechPP { get; set; }
        public float PassPP { get; set; }
        public float Accuracy { get; set; }
        public float Weight { get; set; }
    }

    public class ComparisonStats
    {
        public int CurrentPlayerCount { get; set; }
        public int ComparisonPlayerCount { get; set; }
        public int CurrentScoreCount { get; set; }
        public int ComparisonScoreCount { get; set; }
        public int PlayerCountDiff { get; set; }
        public int ScoreCountDiff { get; set; }
    }

    public class PlayerComparisonResult
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int CurrentRank { get; set; }
        public int ComparisonRank { get; set; }
        public int RankDiff { get; set; }
        public float CurrentPp { get; set; }
        public float ComparisonPp { get; set; }
        public float PpDiff { get; set; }
        public float AccPpDiff { get; set; }
        public float TechPpDiff { get; set; }
        public float PassPpDiff { get; set; }
    }

    public class MapComparisonResult
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ModeName { get; set; }
        public string DifficultyName { get; set; }
        public float CurrentStars { get; set; }
        public float ComparisonStars { get; set; }
        public float StarsDiff { get; set; }
        public float CurrentAccRating { get; set; }
        public float ComparisonAccRating { get; set; }
        public float AccRatingDiff { get; set; }
        public float CurrentPassRating { get; set; }
        public float ComparisonPassRating { get; set; }
        public float PassRatingDiff { get; set; }
        public float CurrentTechRating { get; set; }
        public float ComparisonTechRating { get; set; }
        public float TechRatingDiff { get; set; }
    }

    public class MegametricComparisonResult
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ModeName { get; set; }
        public string DifficultyName { get; set; }
        public float CurrentMegametric125 { get; set; }
        public float ComparisonMegametric125 { get; set; }
        public float Megametric125Diff { get; set; }
        public float CurrentMegametric75 { get; set; }
        public float ComparisonMegametric75 { get; set; }
        public float Megametric75Diff { get; set; }
        public float CurrentMegametric40 { get; set; }
        public float ComparisonMegametric40 { get; set; }
        public float Megametric40Diff { get; set; }
        public int CurrentOutlierCount { get; set; }
        public int ComparisonOutlierCount { get; set; }
        public int OutlierCountDiff { get; set; }
        public float CurrentOutlierPercentage { get; set; }
        public float ComparisonOutlierPercentage { get; set; }
    }
}
