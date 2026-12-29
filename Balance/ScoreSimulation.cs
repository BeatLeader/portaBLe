using portaBLe.Refresh;

namespace portaBLe.Balance;

/// <summary>
/// What the top players' scores on the hardest maps should be once those maps are grinded as much as the others
/// (docs/balance-goals.md, "Simulated scores"). Their scores there are still rising: on maps predicted under 96%, scores set in a map's
/// first months sit about half a point under the players' own trend, and those set two years later reach it, while maps of 96-96.5%
/// barely move with time. The balance goals use the simulated scores where the real ones are lower, on those maps only.
///
/// Per player (the TopPlayers best): acc = level(calendar quarter) + slope x predicted acc, on their nomod scores of maps predicted
/// FitLow to FitHigh. The slope is fitted within quarters (the players improve), each quarter's level is the 75th percentile of its
/// scores' residuals (their better efforts), with at least QuarterScores scores. Stable players only: the quarter-adjusted 75th
/// percentile by 0.25-point bins of predicted acc stays within MaxResidual of the line. A player's simulated acc on a map predicted
/// under FitLow they've played uses their latest quarter's level. Checked by extrapolating 96.5-98.5% to 96-96.5%, where the scores are mature:
/// -0.11 points (median).
/// </summary>
public static class ScoreSimulation
{
    public const int TopPlayers = 300;
    public const double FitLow = 0.96, FitHigh = 0.985;
    private const int QuarterScores = 8;
    private const int MinQuarters = 2;
    private const double Bin = 0.0025;
    private const int BinScores = 3, MinBins = 6;
    private const double MaxResidual = 0.0025;
    private const double MinSlope = 0.5, MaxSlope = 2.5;
    private const double MaxAcc = 0.9999;

    /// <summary>A stable player's trend: acc = Level + Slope x predicted acc (Level: their latest quarter's)</summary>
    public record Trend(int Player, double Slope, double Level);

    /// <summary>Simulated acc and pp of a player on a map (a map predicted under FitLow)</summary>
    public record Score(int Player, int Map, float Accuracy, float Pp);

    public sealed class Result
    {
        public List<Trend> Trends = new();
        public List<Score> Scores = new();
        // The maps simulated: predicted under FitLow
        public bool[] Simulated = Array.Empty<bool>();
    }

    public static Result Run(ScoreSet data, Evaluation e)
    {
        var top = Enumerable.Range(0, data.PlayerCount).Where(p => e.PlayerRank[p] >= 1 && e.PlayerRank[p] <= TopPlayers).ToList();
        var trends = new Trend?[top.Count];
        Parallel.For(0, top.Count, i => trends[i] = Fit(data, top[i]));

        var result = new Result
        {
            Trends = trends.OfType<Trend>().ToList(),
            Simulated = data.Maps.Select(m => m.Leaderboard.PredictedAcc > 0 && m.Leaderboard.PredictedAcc < FitLow).ToArray(),
        };
        var scores = new System.Collections.Concurrent.ConcurrentBag<Score>();
        Parallel.ForEach(result.Trends, trend =>
        {
            // Only the maps the player has played: simulating every strong player on every map would give each map far more strong
            // players than it has, and its top 10 would be the best of many
            foreach (int m in data.PlayerScores[trend.Player].Select(s => data.ScoreMap[s]).Distinct())
            {
                if (!result.Simulated[m]) continue;
                var lb = data.Maps[m].Leaderboard;
                // The trend is fitted on full combos (96-98% maps have almost no misses); on the hardest maps players miss, and lose
                // the miss cost the acc rating allows for (RatingMath.ExpectedAcc)
                double missCost = lb.PredictedAcc - RatingMath.ExpectedAcc(lb);
                float acc = (float)Math.Min(trend.Level + trend.Slope * lb.PredictedAcc - missCost, MaxAcc);
                if (!(acc > 0)) continue;
                float pp = RatingMath.PpOf(acc, "", lb).Pp;
                if (float.IsFinite(pp) && pp > 0) scores.Add(new Score(trend.Player, m, acc, pp));
            }
        });
        result.Scores = scores.ToList();
        return result;
    }

    // Null: not enough scores, or not stable
    private static Trend? Fit(ScoreSet data, int player)
    {
        var fit = new List<(double Predicted, double Acc, int Quarter)>();
        foreach (int s in data.PlayerScores[player])
        {
            if (data.ScoreModifiers[s].Length != 0 || !(data.ScoreAcc[s] > 0 && data.ScoreAcc[s] <= 1)) continue;
            double predicted = data.Maps[data.ScoreMap[s]].Leaderboard.PredictedAcc;
            if (predicted >= FitLow && predicted < FitHigh) fit.Add((predicted, data.ScoreAcc[s], Quarter(data.ScoreTime[s])));
        }
        var quarters = fit.GroupBy(f => f.Quarter).Where(g => g.Count() >= QuarterScores).ToDictionary(g => g.Key, g => g.ToList());
        if (quarters.Count < MinQuarters) return null;

        // The slope within quarters
        double sxx = 0, sxy = 0;
        foreach (var scores in quarters.Values)
        {
            double mx = scores.Average(f => f.Predicted), my = scores.Average(f => f.Acc);
            foreach (var f in scores)
            {
                sxx += (f.Predicted - mx) * (f.Predicted - mx);
                sxy += (f.Predicted - mx) * (f.Acc - my);
            }
        }
        if (sxx <= 0) return null;
        double slope = sxy / sxx;
        if (slope < MinSlope || slope > MaxSlope) return null;
        var level = quarters.ToDictionary(q => q.Key, q => Quantile(q.Value.Select(f => f.Acc - slope * f.Predicted), 0.75));

        // Stable: the quarter-adjusted 75th percentile by bin against the line
        double reference = level.Values.Average();
        var bins = fit.Where(f => level.ContainsKey(f.Quarter)).GroupBy(f => (int)(f.Predicted / Bin))
            .Where(g => g.Count() >= BinScores)
            .Select(g => (X: (g.Key + 0.5) * Bin, Y: Quantile(g.Select(f => f.Acc - level[f.Quarter] + reference), 0.75))).ToList();
        if (bins.Count < MinBins) return null;
        double residual = Math.Sqrt(bins.Average(b => Math.Pow(b.Y - reference - slope * b.X, 2)));
        if (residual > MaxResidual) return null;

        return new Trend(player, slope, level[level.Keys.Max()]);
    }

    private static int Quarter(int unixSeconds)
    {
        var date = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
        return date.Year * 4 + (date.Month - 1) / 3;
    }

    // As the research script (sweep-tech/simulate2.py): the value at floor(q x (n - 1))
    private static double Quantile(IEnumerable<double> values, double q)
    {
        var sorted = values.Order().ToList();
        return sorted[(int)(q * (sorted.Count - 1))];
    }
}
