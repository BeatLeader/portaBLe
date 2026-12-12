using portaBLe.Balance;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// What a top play on a map would get, for maps nobody strong has played yet: its pp at the predicted acc plus how far above it
// the world's best typically land on maps of its stars, or the best specialists on maps of its kind
public class TopPlayEstimator
{
    // World's best: maps that the top players have played, in 1-star ranges
    private const int TopPlayers = 100;
    public const int MinTopPlays = 10;
    private const int MinMapsPerRange = 5;
    // Specialists: the best players of each kind of map (MapKinds), by their 5 best plays on it
    private const int SpecialistMaxRank = 3000;
    private const int SpecialistMinPlays = 5;
    private const int Specialists = 3;
    private const int SpecialistBestPlays = 10;
    private const int MinScoresForShares = 10;

    private readonly List<Leaderboard> maps;
    private readonly int[] kinds;
    private readonly float[] bestAcc;
    private readonly int[] topPlayCounts;
    private readonly Dictionary<int, List<List<(float Pp, double AccGap)>>> specialistPlays = new();   // by kind, then player
    private List<(double Stars, double AccGap)> topAccGaps = new();
    private Dictionary<int, double> specialistAccGaps = new();

    // ppShares: the pass and tech shares of the pp of each map's nomod scores
    public TopPlayEstimator(List<Leaderboard> maps, List<List<(double Pass, double Tech)>> ppShares)
    {
        this.maps = maps;
        bestAcc = new float[maps.Count];
        topPlayCounts = new int[maps.Count];
        kinds = MapKinds.Of(maps.Select(m => (double)m.Stars).ToArray(), ppShares.Select(shares => shares.Count < MinScoresForShares
            ? ((double, double)?)null
            : (Statistics.Median(shares.Select(s => s.Pass)), Statistics.Median(shares.Select(s => s.Tech)))).ToArray());
    }

    // A player's nomod plays. rank: from 0
    public void Add(int rank, List<(int Map, float Pp, float Accuracy)> plays)
    {
        foreach (var play in plays)
        {
            bestAcc[play.Map] = Math.Max(bestAcc[play.Map], play.Accuracy);
            if (rank < TopPlayers) topPlayCounts[play.Map]++;
        }
        if (rank >= SpecialistMaxRank) return;
        foreach (var kind in plays.Where(p => kinds[p.Map] >= 0 && maps[p.Map].PredictedAcc > 0).GroupBy(p => kinds[p.Map]))
        {
            if (!specialistPlays.TryGetValue(kind.Key, out var players)) specialistPlays[kind.Key] = players = new();
            players.Add(kind.Select(p => (p.Pp, (double)(p.Accuracy - maps[p.Map].PredictedAcc))).ToList());
        }
    }

    // After every player
    public void Finish()
    {
        topAccGaps = Enumerable.Range(0, maps.Count).Where(i => topPlayCounts[i] >= MinTopPlays && maps[i].PredictedAcc > 0)
            .GroupBy(i => (int)Math.Floor(maps[i].Stars)).Where(range => range.Count() >= MinMapsPerRange)
            .Select(range => (range.Key + 0.5, Statistics.Median(range.Select(i => (double)(bestAcc[i] - maps[i].PredictedAcc)))))
            .OrderBy(range => range.Item1).ToList();

        foreach (var (kind, players) in specialistPlays)
        {
            var specialists = players.Where(plays => plays.Count >= SpecialistMinPlays)
                .Select(plays => plays.OrderByDescending(p => p.Pp).ToList())
                .OrderByDescending(plays => plays.Take(5).Average(p => p.Pp)).Take(Specialists).ToList();
            if (specialists.Count > 0)
                specialistAccGaps[kind] = specialists.Max(plays => Statistics.Median(plays.Take(SpecialistBestPlays).Select(p => p.AccGap)));
        }
    }

    // Sets the emulated and specialist top plays of a map
    public void Estimate(int map, Leaderboard update)
    {
        var leaderboard = maps[map];
        if (leaderboard.PredictedAcc <= 0) return;
        float PpAt(float acc) => RatingMath.PpOf(acc, "", leaderboard).Pp;

        double topGap = TopAccGap(leaderboard.Stars);
        update.EmulatedTopAcc = (float)Math.Min(leaderboard.PredictedAcc + topGap, 1.0);
        update.EmulatedTopPp = PpAt(update.EmulatedTopAcc.Value);

        // Some kinds' specialists stay under the typical top play
        double specialistGap = kinds[map] >= 0 && specialistAccGaps.TryGetValue(kinds[map], out double gap) ? Math.Max(gap, topGap) : topGap;
        update.SpecialistTopAcc = (float)Math.Min(leaderboard.PredictedAcc + specialistGap, 1.0);
        update.SpecialistTopPp = PpAt(update.SpecialistTopAcc.Value);
    }

    // Between the middles of the star ranges, flat past the first and last
    private double TopAccGap(double stars)
    {
        if (topAccGaps.Count == 0) return 0;
        if (stars <= topAccGaps[0].Stars) return topAccGaps[0].AccGap;
        if (stars >= topAccGaps[^1].Stars) return topAccGaps[^1].AccGap;
        int next = topAccGaps.FindIndex(range => range.Stars > stars);
        var (low, high) = (topAccGaps[next - 1], topAccGaps[next]);
        return low.AccGap + (high.AccGap - low.AccGap) * (stars - low.Stars) / (high.Stars - low.Stars);
    }
}
