using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using RatingAPI.Pp;
using System.Diagnostics;

namespace portaBLe.Refresh;

// The scores' pp, ranks and weights and the players' totals and ranks, from the ratings. Everything is computed in memory and
// each score is written once.
public static class ScoresPlayersRefresh
{
    private const int WriteChunk = 500_000;
    // Each score of a player's profile counts this times the one above it
    public const float WeightDecay = 0.965f;
    // Scores past this one in a profile weigh 0
    private const int MaxWeighted = 10000;

    private struct ScoreRow
    {
        public int Id;
        public int Leaderboard;
        public int Player;
        public float Accuracy;
        public string Modifiers;
        public ScorePp Pp;
        public float Weight;
        public int Rank;
    }

    public static async Task Run(AppContext dbContext)
    {
        var timer = Stopwatch.StartNew();
        Console.WriteLine("Recalculating scores and players");
        var leaderboards = await dbContext.Leaderboards.AsNoTracking().Include(lb => lb.ModifiersRating).ToListAsync();
        var players = await dbContext.Players.AsNoTracking().Select(p => new Player { Id = p.Id, Country = p.Country }).ToListAsync();
        var scores = await LoadScores(dbContext, leaderboards, players);

        Parallel.For(0, scores.Length, i =>
        {
            ref var score = ref scores[i];
            var pp = RatingMath.PpOf(score.Accuracy, score.Modifiers, leaderboards[score.Leaderboard]);
            score.Pp = float.IsNaN(pp.Pp) ? pp with { Pp = 0 } : pp;
        });
        RankScores(scores, leaderboards.Count);
        var ranked = RankPlayers(scores, players);

        Console.WriteLine($"Writing {scores.Length} scores and {ranked.Count} players");
        foreach (var chunk in scores.Chunk(WriteChunk))
        {
            await dbContext.BulkUpdateAsync(chunk.Select(s => new Score
            {
                Id = s.Id, Rank = s.Rank, Weight = s.Weight,
                Pp = s.Pp.Pp, BonusPp = s.Pp.Bonus, PassPP = s.Pp.Pass, AccPP = s.Pp.Acc, TechPP = s.Pp.Tech,
            }).ToList(), s => new { s.Rank, s.Weight, s.Pp, s.BonusPp, s.PassPP, s.AccPP, s.TechPP });
        }
        await dbContext.BulkUpdateAsync(ranked, p => new { p.Rank, p.CountryRank, p.Pp, p.TopPp, p.AccPp, p.PassPp, p.TechPp, p.RankedPlayCount });
        Console.WriteLine($"Scores and players done in {timer.Elapsed:mm\\:ss}");
    }

    // Scores whose leaderboard or player isn't in the database are left out
    private static async Task<ScoreRow[]> LoadScores(AppContext dbContext, List<Leaderboard> leaderboards, List<Player> players)
    {
        var leaderboardIndex = leaderboards.Select((lb, i) => (lb.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var playerIndex = players.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var stored = await dbContext.Scores.AsNoTracking()
            .Select(s => new { s.Id, s.LeaderboardId, s.PlayerId, s.Accuracy, s.Modifiers }).ToListAsync();
        var scores = new List<ScoreRow>(stored.Count);
        foreach (var s in stored)
        {
            if (s.LeaderboardId == null || s.PlayerId == null) continue;
            if (!leaderboardIndex.TryGetValue(s.LeaderboardId, out int lb) || !playerIndex.TryGetValue(s.PlayerId, out int player)) continue;
            scores.Add(new ScoreRow { Id = s.Id, Leaderboard = lb, Player = player, Accuracy = s.Accuracy, Modifiers = s.Modifiers ?? "" });
        }
        return scores.ToArray();
    }

    // A leaderboard's order: pp rounded to 0.01, then accuracy rounded to 0.01%
    private static void RankScores(ScoreRow[] scores, int leaderboardCount)
    {
        Parallel.ForEach(GroupIndices(scores, s => s.Leaderboard, leaderboardCount), leaderboard =>
        {
            leaderboard.Sort((a, b) =>
            {
                int order = Math.Round(scores[b].Pp.Pp, 2).CompareTo(Math.Round(scores[a].Pp.Pp, 2));
                if (order == 0) order = Math.Round(scores[b].Accuracy, 4).CompareTo(Math.Round(scores[a].Accuracy, 4));
                return order != 0 ? order : scores[a].Id.CompareTo(scores[b].Id);
            });
            for (int i = 0; i < leaderboard.Count; i++) scores[leaderboard[i]].Rank = i + 1;
        });
    }

    // Sets the scores' weights and returns the players that have scores, ranked
    private static List<Player> RankPlayers(ScoreRow[] scores, List<Player> players)
    {
        var profiles = GroupIndices(scores, s => s.Player, players.Count);
        Parallel.For(0, players.Count, p =>
        {
            var profile = profiles[p];
            if (profile.Count == 0) return;
            profile.Sort((a, b) =>
            {
                int order = scores[b].Pp.Pp.CompareTo(scores[a].Pp.Pp);
                return order != 0 ? order : scores[a].Id.CompareTo(scores[b].Id);
            });
            var player = players[p];
            for (int i = 0; i < profile.Count; i++)
            {
                ref var score = ref scores[profile[i]];
                float weight = i < MaxWeighted ? MathF.Pow(WeightDecay, i) : 0f;
                score.Weight = weight;
                player.Pp += score.Pp.Pp * weight;
                player.AccPp += score.Pp.Acc * weight;
                player.TechPp += score.Pp.Tech * weight;
                player.PassPp += score.Pp.Pass * weight;
            }
            player.TopPp = scores[profile[0]].Pp.Pp;
            player.RankedPlayCount = profile.Count;
        });

        var ranked = players.Where(p => p.RankedPlayCount > 0).OrderByDescending(p => p.Pp).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
        var countries = new Dictionary<string, int>();
        for (int i = 0; i < ranked.Count; i++)
        {
            ranked[i].Rank = i + 1;
            if (string.IsNullOrEmpty(ranked[i].Country)) continue;
            ranked[i].CountryRank = countries[ranked[i].Country] = countries.GetValueOrDefault(ranked[i].Country) + 1;
        }
        return ranked;
    }

    // The scores' indices by a key from 0 to count - 1, in score order
    private static List<int>[] GroupIndices(ScoreRow[] scores, Func<ScoreRow, int> key, int count)
    {
        var groups = new List<int>[count];
        for (int g = 0; g < count; g++) groups[g] = new List<int>();
        for (int i = 0; i < scores.Length; i++) groups[key(scores[i])].Add(i);
        return groups;
    }
}
