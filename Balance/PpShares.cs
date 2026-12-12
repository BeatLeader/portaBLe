using portaBLe.DB;
using portaBLe.Refresh;

namespace portaBLe.Balance;

// What a map's pp is made of, at its predicted acc without modifiers: the kind of map it is
public readonly record struct PpShares(double Pass, double Acc, double Tech)
{
    // Null: no predicted acc or no pp
    public static PpShares? Of(Leaderboard lb)
    {
        if (lb.PredictedAcc <= 0 || lb.PredictedAcc >= 1) return null;
        var pp = RatingMath.PpAtPredicted(lb);
        double total = pp.Pass + pp.Acc + pp.Tech;
        return total > 0 ? new PpShares(pp.Pass / total, pp.Acc / total, pp.Tech / total) : null;
    }

    public static PpShares?[] Of(ScoreSet data)
    {
        var shares = new PpShares?[data.Maps.Length];
        Parallel.For(0, shares.Length, m => shares[m] = Of(data.Maps[m].Leaderboard));
        return shares;
    }
}
