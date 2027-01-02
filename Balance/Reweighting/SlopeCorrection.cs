using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// Correcting single maps drifts the balance between kinds of maps by itself. This takes the pass share, tech share and predicted
// acc slopes back to what they were, with one term per slope on every map's multiplier. At the base stars: at the real ones the
// slopes are too non-linear.
public sealed class SlopeCorrection
{
    private const int Slopes = 3;   // pass share, tech share, predicted acc

    private readonly ReweightContext Context;
    private readonly double[][] Terms;   // [slope][map]
    private readonly double[,] StartJacobian;

    public SlopeCorrection(ReweightContext context)
    {
        Context = context;
        Terms = BuildTerms();
        StartJacobian = MeasureJacobian();
    }

    // logM plus one Newton step from the start's Jacobian, centered. beta: the size of each term
    public double[] Step(double[] logM, bool[] maps, out double[] beta)
    {
        var balance = Context.Measure(logM, true).Balance;
        beta = LinearAlgebra.Solve(StartJacobian, Off(balance).Select(v => -v).ToArray())
            .Select(b => Math.Clamp(b, -SlopeCorrectionMax, SlopeCorrectionMax)).ToArray();
        return Context.Center(WithTerms(logM, beta), maps);
    }

    // The sizes of the terms that take the slopes back to the start's (Newton, then Broyden updates of the Jacobian), from the
    // fitted point. tried: every point tried is added to it.
    public ReweightPoint Search(ReweightPoint fitted, List<ReweightPoint> tried)
    {
        ReweightPoint At(double[] beta)
        {
            var logM = Context.Center(WithTerms(fitted.LogM, beta), Context.Moves);
            var balance = Context.Measure(logM, true).Balance;
            var point = fitted.With(logM, balance, BalanceGuard.Ok(Context.Start.Balance, balance));
            point.SlopeCorrection = fitted.SlopeCorrection.Length == Slopes ? fitted.SlopeCorrection.Zip(beta, (a, b) => a + b).ToArray() : (double[])beta.Clone();
            tried.Add(point);
            Context.Log($"slope correction: terms {Describe(beta)}: worth spread {balance.WorthSpread:0.0000}, slopes {Describe(balance)}{(point.GuardOk ? "" : " (guard)")}");
            return point;
        }

        double Size(ReweightPoint p) => Off(p.Balance).Max(Math.Abs);
        var best = fitted.GuardOk ? fitted : null;
        var current = Off(fitted.Balance);
        if (current.Max(Math.Abs) > SlopeCorrectionTolerance)
        {
            var jacobian = (double[,])StartJacobian.Clone();
            var beta = new double[Slopes];
            for (int iteration = 0; iteration < SlopeCorrectionSteps; iteration++)
            {
                var delta = LinearAlgebra.Solve(jacobian, current.Select(v => -v).ToArray());
                var next = beta.Zip(delta, (b, d) => Math.Clamp(b + d, -SlopeCorrectionMax, SlopeCorrectionMax)).ToArray();
                var point = At(next);
                if (point.GuardOk && (best == null || Size(point) < Size(best))) best = point;
                var off = Off(point.Balance);
                if (off.Max(Math.Abs) <= SlopeCorrectionTolerance) break;

                // Broyden: J += (df - J db) db' / (db' db)
                var step = next.Zip(beta, (a, b) => a - b).ToArray();
                double norm = step.Sum(v => v * v);
                if (norm < 1e-18) break;
                for (int r = 0; r < Slopes; r++)
                {
                    double predicted = 0;
                    for (int f = 0; f < Slopes; f++) predicted += jacobian[r, f] * step[f];
                    double error = off[r] - current[r] - predicted;
                    for (int f = 0; f < Slopes; f++) jacobian[r, f] += error * step[f] / norm;
                }
                beta = next;
                current = off;
            }
        }
        if (best == null)
        {
            best = tried.Append(fitted).OrderBy(Size).First();
            Context.Log($"WARNING: no slope correction point passes the balance guard, keeping the closest (see acc-reweight.json, SlopeCorrections)");
        }
        Context.Log($"slope correction: slopes {Describe(fitted.Balance)} -> {Describe(best.Balance)} (aim {Describe(Context.Start.Balance)}), worth spread {fitted.Balance.WorthSpread:0.0000} -> {best.Balance.WorthSpread:0.0000}");
        return best;
    }

    private static double[] SlopesOf(BalanceStats b) => new[] { b.PassShareSlope, b.TechShareSlope, b.PredictedAccSlope };
    private static string Describe(double[] values) => string.Join(" ", values.Select(v => FormattableString.Invariant($"{v:+0.0000;-0.0000}")));
    private static string Describe(BalanceStats b) => Describe(SlopesOf(b));

    // The slopes minus the start's
    private double[] Off(BalanceStats b) => SlopesOf(b).Zip(SlopesOf(Context.Start.Balance), (now, start) => now - start).ToArray();

    private double[] WithTerms(double[] logM, double[] beta)
    {
        var result = (double[])logM.Clone();
        for (int f = 0; f < beta.Length; f++)
            for (int i = 0; i < result.Length; i++) result[i] += beta[f] * Terms[f][i];
        return result;
    }

    // Each slope's term: minus how far the map's feature is from what maps of its stars average (StarFeatures), in standard deviations, over
    // its Prior (0 for the maps that don't move)
    private double[][] BuildTerms()
    {
        var maps = Context.Unweighted.Maps;
        var shares = PpShares.Of(Context.Unweighted);
        var features = new Func<int, double>[] { i => shares[i]?.Pass ?? 0, i => shares[i]?.Tech ?? 0, i => (double)maps[i].Leaderboard.PredictedAcc * 100 };
        var moved = Enumerable.Range(0, maps.Length).Where(i => Context.Moves[i]).ToArray();
        var stars = Context.StarFeatures();
        var weight = Context.Moves.Select(m => m ? 1.0 : 0.0).ToArray();
        double?[] values(Func<int, double> feature) => Enumerable.Range(0, maps.Length).Select(i => (double?)feature(i)).ToArray();
        return features.Select(feature =>
        {
            var residual = LinearAlgebra.Residuals(stars, values(feature), weight);
            var deviation = new double[maps.Length];
            foreach (int i in moved) deviation[i] = residual[i]!.Value;
            double squares = moved.Sum(i => deviation[i] * deviation[i]);
            double sd = squares > 0 ? Math.Sqrt(squares / moved.Length) : 1;
            var term = new double[maps.Length];
            foreach (int i in moved) term[i] = -deviation[i] / sd / Context.Prior[i];
            return term;
        }).ToArray();
    }

    // How much each slope (rows) moves with each term (columns), before any map moves: one step of each
    private double[,] MeasureJacobian()
    {
        var jacobian = new double[Slopes, Slopes];
        Parallel.For(0, Slopes, new ParallelOptions { MaxDegreeOfParallelism = CandidateParallelism }, f =>
        {
            var beta = new double[Slopes];
            beta[f] = SlopeCorrectionStep;
            var balance = Context.Measure(Context.Center(WithTerms(new double[Context.MapCount], beta), Context.Moves), true).Balance;
            var off = Off(balance);
            for (int r = 0; r < Slopes; r++) jacobian[r, f] = off[r] / SlopeCorrectionStep;
        });
        Context.Log($"slope correction ready");
        return jacobian;
    }
}
