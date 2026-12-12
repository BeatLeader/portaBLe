namespace portaBLe.Balance.Reweighting;

// What a reweight may not break: the balance between kinds of maps, within GuardTolerance / GapTolerance of what it was
public static class BalanceGuard
{
    // How much further from 0 a part of the balance may still go (under 0 fails)
    public readonly record struct Margin(string Name, double Left, double Tolerance);

    public static bool Ok(BalanceStats start, BalanceStats balance) => Margins(start, balance).All(m => m.Left >= 0);

    public static List<Margin> Margins(BalanceStats start, BalanceStats balance)
    {
        Margin Of(string name, Func<BalanceStats, double> part, double tolerance) =>
            new(name, Math.Abs(part(start)) + tolerance - Math.Abs(part(balance)), tolerance);

        double slope = ReweightSettings.GuardTolerance, gap = ReweightSettings.GapTolerance;
        return new List<Margin>
        {
            Of("pass share slope", b => b.PassShareSlope, slope),
            Of("tech share slope", b => b.TechShareSlope, slope),
            Of("acc share slope", b => b.AccShareSlope, slope),
            Of("predicted acc slope", b => b.PredictedAccSlope, slope),
            Of("OneSaber gap", b => b.OneSaberGap, gap),
            Of("pass share gap", b => b.PassShareGap, gap),
            Of("tech share gap", b => b.TechShareGap, gap),
            Of("predicted acc gap", b => b.PredictedAccGap, gap),
        };
    }
}
