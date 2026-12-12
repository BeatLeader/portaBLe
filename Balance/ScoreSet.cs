using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Refresh;

namespace portaBLe.Balance;

// A map in a ScoreSet
public sealed class MapInfo
{
    public Leaderboard Leaderboard = null!;
    public float Stars;
    public int StarBand;   // StarRanges.Of(Stars)
    public int[] Scores = Array.Empty<int>();

    public bool IsOneSaber => RatingMath.IsOneSaber(Leaderboard.ModeName);
    public bool IsStandard => string.Equals(Leaderboard.ModeName, "Standard", StringComparison.OrdinalIgnoreCase);
}

// Every map and score of a database in memory, as arrays, so the balance tools can re-score them with other ratings many times
// (Evaluation.Of). Maps, scores and players are indices in these arrays.
public sealed class ScoreSet
{
    public MapInfo[] Maps = Array.Empty<MapInfo>();
    public int[] ScoreMap = Array.Empty<int>();
    public int[] ScorePlayer = Array.Empty<int>();
    public float[] ScoreAcc = Array.Empty<float>();
    public string[] ScoreModifiers = Array.Empty<string>();
    public sbyte[] ScoreSpeed = Array.Empty<sbyte>();   // WorthSpeeds.OfWorth(ScoreModifiers)
    public sbyte[] ScorePpSpeed = Array.Empty<sbyte>();   // WorthSpeeds.OfPp(ScoreModifiers)
    public int[] ScoreTime = Array.Empty<int>();   // Score.Timepost (unix seconds)
    // The scores' stored pp, total then pass / acc / tech (WorthMeasure.UseStoredPp only, empty otherwise)
    public float[][] StoredPp = Array.Empty<float[]>();
    public int[][] PlayerScores = Array.Empty<int[]>();
    public string[] PlayerIds = Array.Empty<string>();
    public int PlayerCount;

    // The worth item (WorthSpeeds) of a score; its ScoreSpeed must be 0 or more
    public int ItemOf(int score) => ScoreMap[score] * WorthSpeeds.Count + ScoreSpeed[score];

    // The same scores on maps with other ratings
    public ScoreSet WithMaps(MapInfo[] maps)
    {
        var copy = (ScoreSet)MemberwiseClone();
        copy.Maps = maps;
        copy.StoredPp = Array.Empty<float[]>();   // paid by the old ratings
        return copy;
    }

    // Load with each map at the stars of its stored ratings (the stored stars may not be refreshed yet)
    public static async Task<ScoreSet> LoadWithStars(AppContext dbContext)
    {
        var data = await Load(dbContext);
        Parallel.ForEach(data.Maps, map =>
        {
            map.Stars = WorthMeasure.UseStoredPp ? map.Leaderboard.Stars : RatingMath.StarsOf(map.Leaderboard);
            map.StarBand = StarRanges.Of(map.Stars);
        });
        return data;
    }

    // The maps' Stars and StarBand aren't set
    public static async Task<ScoreSet> Load(AppContext dbContext)
    {
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Include(l => l.ModifiersRating).ToListAsync();
        var mapIndex = new Dictionary<string, int>(leaderboards.Count);
        var maps = new MapInfo[leaderboards.Count];
        for (int i = 0; i < leaderboards.Count; i++)
        {
            mapIndex[leaderboards[i].Id] = i;
            maps[i] = new MapInfo { Leaderboard = leaderboards[i] };
        }

        var scores = await dbContext.Scores.AsNoTracking()
            .Select(s => new { s.LeaderboardId, s.PlayerId, s.Accuracy, s.Modifiers, s.Timepost, s.Pp, s.PassPP, s.AccPP, s.TechPP })
            .ToListAsync();
        var storedPp = WorthMeasure.UseStoredPp ? new[] { new List<float>(), new List<float>(), new List<float>(), new List<float>() } : null;

        var playerIndex = new Dictionary<string, int>();
        var interned = new Dictionary<string, string>();
        var scoreMap = new List<int>(scores.Count);
        var scorePlayer = new List<int>(scores.Count);
        var scoreAcc = new List<float>(scores.Count);
        var scoreModifiers = new List<string>(scores.Count);
        var scoreSpeed = new List<sbyte>(scores.Count);
        var scorePpSpeed = new List<sbyte>(scores.Count);
        var speeds = new Dictionary<string, (sbyte Worth, sbyte Pp)>();
        var scoreTime = new List<int>(scores.Count);
        foreach (var s in scores)
        {
            if (s.LeaderboardId == null || s.PlayerId == null || !mapIndex.TryGetValue(s.LeaderboardId, out int map)) continue;
            if (!playerIndex.TryGetValue(s.PlayerId, out int player))
            {
                player = playerIndex.Count;
                playerIndex[s.PlayerId] = player;
            }
            var modifiers = s.Modifiers ?? "";
            if (!interned.TryGetValue(modifiers, out var shared)) interned[modifiers] = shared = modifiers;
            if (!speeds.TryGetValue(shared, out var speed)) speeds[shared] = speed = (WorthSpeeds.OfWorth(shared), WorthSpeeds.OfPp(shared));
            scoreMap.Add(map);
            scorePlayer.Add(player);
            scoreAcc.Add(s.Accuracy);
            scoreModifiers.Add(shared);
            scoreSpeed.Add(speed.Worth);
            scorePpSpeed.Add(speed.Pp);
            scoreTime.Add(s.Timepost);
            if (storedPp != null)
            {
                storedPp[0].Add(s.Pp);
                storedPp[1].Add(s.PassPP);
                storedPp[2].Add(s.AccPP);
                storedPp[3].Add(s.TechPP);
            }
        }

        var byMap = new List<int>[maps.Length];
        var byPlayer = new List<int>[playerIndex.Count];
        for (int i = 0; i < byMap.Length; i++) byMap[i] = new List<int>();
        for (int i = 0; i < byPlayer.Length; i++) byPlayer[i] = new List<int>();
        for (int s = 0; s < scoreMap.Count; s++)
        {
            byMap[scoreMap[s]].Add(s);
            byPlayer[scorePlayer[s]].Add(s);
        }
        for (int i = 0; i < maps.Length; i++) maps[i].Scores = byMap[i].ToArray();

        return new ScoreSet
        {
            Maps = maps,
            ScoreMap = scoreMap.ToArray(),
            ScorePlayer = scorePlayer.ToArray(),
            ScoreAcc = scoreAcc.ToArray(),
            ScoreModifiers = scoreModifiers.ToArray(),
            ScoreSpeed = scoreSpeed.ToArray(),
            ScorePpSpeed = scorePpSpeed.ToArray(),
            ScoreTime = scoreTime.ToArray(),
            StoredPp = storedPp?.Select(l => l.ToArray()).ToArray() ?? Array.Empty<float[]>(),
            PlayerScores = byPlayer.Select(l => l.ToArray()).ToArray(),
            PlayerIds = playerIndex.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray(),
            PlayerCount = playerIndex.Count,
        };
    }
}
