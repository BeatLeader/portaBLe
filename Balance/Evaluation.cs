using portaBLe.Refresh;
using RatingAPI.Pp;

namespace portaBLe.Balance;

// Every score's pp and every player's weighted pp and rank with a ScoreSet's ratings and PpFormula.Current
public sealed class Evaluation
{
        public float[] Pp = Array.Empty<float>();
        public float[] Weight = Array.Empty<float>();
        public float[] PassPp = Array.Empty<float>();
        public float[] AccPp = Array.Empty<float>();
        public float[] TechPp = Array.Empty<float>();
        public int[] Position = Array.Empty<int>();
        public float[] PlayerPp = Array.Empty<float>();
        public float[] PlayerTopPp = Array.Empty<float>();
        public int[] PlayerRank = Array.Empty<int>();   // 1-based

    public static Evaluation Of(ScoreSet data)
    {
        int scoreCount = data.ScoreMap.Length;
        var e = new Evaluation
        {
            Pp = new float[scoreCount],
            Weight = new float[scoreCount],
            PassPp = new float[scoreCount],
            AccPp = new float[scoreCount],
            TechPp = new float[scoreCount],
            Position = new int[scoreCount],
            PlayerPp = new float[data.PlayerCount],
            PlayerTopPp = new float[data.PlayerCount],
            PlayerRank = new int[data.PlayerCount],
        };

        // Each map's ratings prepared once, by speed modifier (WorthSpeeds)
        int speedCount = WorthSpeeds.Count;
        var prepared = new PreparedRatings?[data.Maps.Length * speedCount];
        Parallel.For(0, data.Maps.Length, m =>
        {
            var lb = data.Maps[m].Leaderboard;
            prepared[m * speedCount] = PpCalculator.Prepare(RatingMath.NomodRatings(lb));
            if (lb.ModifiersRating == null) return;
            for (int k = 1; k < speedCount; k++)
            {
                prepared[m * speedCount + k] = PpCalculator.Prepare(RatingMath.SpeedRatings(lb.ModifiersRating, WorthSpeeds.Names[k], lb.Curve)!.Value);
            }
        });

        Parallel.For(0, scoreCount, s =>
        {
            if (data.StoredPp.Length > 0)
            {
                e.Pp[s] = data.StoredPp[0][s];
                e.PassPp[s] = data.StoredPp[1][s];
                e.AccPp[s] = data.StoredPp[2][s];
                e.TechPp[s] = data.StoredPp[3][s];
                return;
            }
            int m = data.ScoreMap[s];
            int speed = data.ScorePpSpeed[s];
            var pp = PpCalculator.PpOf(data.ScoreAcc[s], data.ScoreModifiers[s], prepared[m * speedCount]!.Value, speed > 0 ? prepared[m * speedCount + speed] : null);
            e.Pp[s] = float.IsFinite(pp.Pp) ? pp.Pp : 0;
            e.PassPp[s] = float.IsFinite(pp.Pass) ? pp.Pass : 0;
            e.AccPp[s] = float.IsFinite(pp.Acc) ? pp.Acc : 0;
            e.TechPp[s] = float.IsFinite(pp.Tech) ? pp.Tech : 0;
        });

        // Weighted pp per player, as ScoresPlayersRefresh: WeightDecay^position
        Parallel.For(0, data.PlayerCount, p =>
        {
            var ordered = data.PlayerScores[p].OrderByDescending(s => e.Pp[s]).ToArray();
            float total = 0, weight = 1;
            for (int i = 0; i < ordered.Length; i++)
            {
                e.Weight[ordered[i]] = weight;
                e.Position[ordered[i]] = i;
                total += e.Pp[ordered[i]] * weight;
                weight *= ScoresPlayersRefresh.WeightDecay;
            }
            e.PlayerPp[p] = total;
            e.PlayerTopPp[p] = ordered.Length > 0 ? e.Pp[ordered[0]] : 0;
        });

        var byPp = Enumerable.Range(0, data.PlayerCount).OrderByDescending(p => e.PlayerPp[p]).ToArray();
        for (int i = 0; i < byPp.Length; i++) e.PlayerRank[byPp[i]] = i + 1;
        return e;
    }
}
