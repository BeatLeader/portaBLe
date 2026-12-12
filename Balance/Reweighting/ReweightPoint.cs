namespace portaBLe.Balance.Reweighting;

// A set of multipliers tried, and what it does to the balance
public sealed class ReweightPoint
{
    public int Split = -1;   // the held-out split it was fitted on (-1: every player)
    public int Pass;
    public double Strength;
    public double[] SlopeCorrection = Array.Empty<double>();   // the slope correction's pass, tech and predicted acc terms (empty: none)
    public double[] LogM = Array.Empty<double>();   // each map's multiplier, in log
    public BalanceStats Balance = new();
    public bool GuardOk;
    public double? HeldOutSpread;

    // The same step of the fit with other multipliers
    public ReweightPoint With(double[] logM, BalanceStats balance, bool guardOk) =>
        new() { Pass = Pass, Strength = Strength, SlopeCorrection = SlopeCorrection, LogM = logM, Balance = balance, GuardOk = guardOk };

    // Mean size of the changes (0.05 = 5%)
    public double MeanChange => LogM.Average(v => Math.Abs(Math.Exp(v) - 1));
    public int MapsChanged => LogM.Count(v => Math.Abs(v) > 0.005);
}
