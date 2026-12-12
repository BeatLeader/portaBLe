using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// The fit, at the base stars: passes that move every map towards its target (ReweightTargets). The step of a map is its gap (log)
// over how much its worth responds to its multiplier. Each pass tries Strengths of that step and keeps the one closest to the
// targets: fixed steps oscillate, because worth responds non-linearly, and any spread of multipliers raises acc heavy maps'
// worth, which the later passes pull back.
public sealed class ReweightFit
{
    private sealed record Candidate(Measurement Measurement, double?[] Worth, double?[]? HeldOutWorth, ReweightPoint Point);

    private readonly ReweightContext Context;
    private readonly SlopeCorrection Slopes;
    // WorthResponse.ByStars' Relative
    private readonly double[] StarResponse;
    private readonly string Label;
    // Only these players' scores count in the worth (null: everyone's); the others check the result (HeldOutSpread)
    private readonly bool[]? FitPlayers, CheckPlayers;

    // The targets of the maps, and every point measured: the start, then each pass's strengths
    public ReweightTargets Targets { get; private set; } = null!;
    public List<ReweightPoint> Points { get; } = new();

    public ReweightFit(ReweightContext context, SlopeCorrection slopes, double[] starResponse, string label, bool[]? fitPlayers = null, bool[]? checkPlayers = null)
    {
        Context = context;
        Slopes = slopes;
        StarResponse = starResponse;
        Label = label;
        FitPlayers = fitPlayers;
        CheckPlayers = checkPlayers;
    }

    // Returns where the passes end. lastStrength: the last pass only tries that one.
    public ReweightPoint Run(int passes, double? lastStrength = null)
    {
        int mapCount = Context.MapCount;
        var current = Measure(new double[mapCount], 0, 0, Array.Empty<double>());
        var startWorth = current.Worth.Select(w => w > -0.99 ? w : null).ToArray();
        Targets = new ReweightTargets(Context, startWorth, WorthMeasure.Evidence(current.Measurement.Data, current.Measurement.E, FitPlayers));
        Record(current);

        for (int pass = 1; pass <= passes; pass++)
        {
            var from = current.Point.LogM;
            var direction = Direction(current, startWorth, pass);
            var strengths = pass == passes && lastStrength is double last ? new[] { last } : Strengths;

            // The candidates are measured at once, then recorded and compared in order
            var candidates = new Candidate[strengths.Length];
            Parallel.For(0, strengths.Length, new ParallelOptions { MaxDegreeOfParallelism = CandidateParallelism }, k =>
            {
                var logM = Context.Center(from.Select((v, i) => v + strengths[k] * direction[i]).ToArray(), Targets.Has);
                logM = Slopes.Step(logM, Targets.Has, out var beta);
                candidates[k] = Measure(logM, pass, strengths[k], beta);
            });
            foreach (var candidate in candidates) Record(candidate);
            current = candidates.MinBy(c => Targets.Distance(c.Worth))!;
        }
        return current.Point;
    }

    private Candidate Measure(double[] logM, int pass, double strength, double[] beta)
    {
        var measured = Context.Measure(logM, true);
        double?[] WorthOf(bool[] players) => WorthMeasure.OfMaps(measured.Data, measured.E, out _, players);
        return new Candidate(measured,
            FitPlayers == null ? measured.Worth : WorthOf(FitPlayers),
            CheckPlayers == null ? null : WorthOf(CheckPlayers),
            new ReweightPoint { Pass = pass, Strength = strength, SlopeCorrection = beta, LogM = logM, Balance = measured.Balance });
    }

    private void Record(Candidate candidate)
    {
        var point = candidate.Point;
        if (candidate.HeldOutWorth != null) point.HeldOutSpread = Targets.Distance(candidate.HeldOutWorth);
        point.GuardOk = BalanceGuard.Ok(Context.Start.Balance, point.Balance);
        Points.Add(point);
        Context.Log($"{Label}: pass {point.Pass} strength {point.Strength:0.00}: worth spread {point.Balance.WorthSpread:0.0000}{(point.HeldOutSpread is double h ? FormattableString.Invariant($" (held out {h:0.0000})") : "")}, mean change {point.MeanChange * 100:0.0}%{(point.GuardOk ? "" : " (guard)")}");
    }

    // The step (log) that should take each map to its target
    private double[] Direction(Candidate current, double?[] startWorth, int pass)
    {
        var evidence = WorthMeasure.Evidence(current.Measurement.Data, current.Measurement.E, FitPlayers);
        // The first pass by how the response depends on stars, the later ones by how each map has responded
        var response = WorthResponse.Measured(Context, current.Point.LogM, current.Worth, startWorth, out _);
        var direction = new double[Context.MapCount];
        for (int i = 0; i < direction.Length; i++)
        {
            if (current.Worth[i] is not double w || w <= -0.99 || Targets.Worth[i] is not double target || evidence[i] == 0) continue;
            direction[i] = -Math.Log((1 + w) / (1 + target)) / (Context.Prior[i] * response[i] * (pass == 1 ? StarResponse[i] : 1));
        }
        return direction;
    }
}
