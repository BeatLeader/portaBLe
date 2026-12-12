using Microsoft.EntityFrameworkCore;
using static System.FormattableString;

namespace portaBLe.Research;

// Picks the leaderboards to check the Analyzer's parity on, for BLReplaysPrepare to read replays of
public static class ParitySample
{
    private const string FileName = "parity-sample.txt";

    // Always checked: a reference for bomb resets
    private static readonly string[] AlwaysPicked = { "192c971" };

    // A spread over the stars, and the maps with the most parity errors and bomb avoidances per second
    public static async Task Write(AppContext dbContext, string webRootPath, int perStar = 8, int resetMaps = 40, int bombMaps = 40)
    {
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Where(lb => lb.ModeName == "Standard" && lb.Stars > 0).ToListAsync();
        var picked = new Dictionary<string, string>();   // id -> why
        void Pick(DB.Leaderboard lb, string why) => picked.TryAdd(lb.Id, Invariant($"{why}, {lb.Stars:0.00}* {lb.Name} [{lb.DifficultyName}]"));

        var random = new Random(42);
        foreach (var range in leaderboards.GroupBy(lb => (int)Math.Floor(lb.Stars)).OrderBy(g => g.Key))
        {
            foreach (var lb in range.OrderBy(_ => random.Next()).Take(perStar)) Pick(lb, $"{range.Key} stars");
        }
        void PickMost(Func<DB.Leaderboard, double> perSecond, int count, string what)
        {
            foreach (var lb in leaderboards.Where(lb => lb.Duration > 30 && !picked.ContainsKey(lb.Id)).OrderByDescending(perSecond).Take(count).ToList())
                Pick(lb, Invariant($"{perSecond(lb):0.00} {what}/s"));
        }
        PickMost(lb => lb.ParityErrors / lb.Duration, resetMaps, "resets");
        PickMost(lb => lb.BombAvoidances / lb.Duration, bombMaps, "bomb avoidances");
        foreach (var lb in leaderboards.Where(lb => AlwaysPicked.Contains(lb.Id))) Pick(lb, "reference");

        var path = Path.Combine(webRootPath, FileName);
        await File.WriteAllLinesAsync(path, picked.Select(p => $"{p.Key}  # {p.Value.Replace('\n', ' ')}"));
        Console.WriteLine($"Picked {picked.Count} leaderboards in {path}. Next: BLReplaysPrepare parity {FileName} --top 10, then paritycheck");
    }
}
