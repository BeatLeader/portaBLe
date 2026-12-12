using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// What each map's worth should become: Applied of the way (in log) to what its kind of map is worth. The kind's worth is a fit of
// worth on the features the balance tuner looks at (ReweightContext.KindFeatures): an imbalance between kinds of maps stays the
// formula's and the tuner's to fix.
public sealed class ReweightTargets
{
    // Null for the maps that don't move
    public readonly double?[] KindWorth;
    public readonly double?[] Worth;
    public readonly bool[] Has;

    // worth: every map's before any change. evidence: the scores each rests on. Sets the maps' bounds in context.
    public ReweightTargets(ReweightContext context, double?[] worth, int[] evidence)
    {
        int mapCount = context.MapCount;
        KindWorth = new double?[mapCount];
        Worth = new double?[mapCount];
        var ones = Enumerable.Repeat(1.0, mapCount).ToArray();
        var residual = LinearAlgebra.Residuals(context.KindFeatures(), worth, ones);
        double normal = ReweightContext.Bound, large = Math.Max(normal, Applied * -Math.Log(1 - LargeGapMaxChange)), lowStar = Applied * -Math.Log(1 - LowStarMaxChange);

        for (int i = 0; i < mapCount; i++)
        {
            context.Lowest[i] = context.Pinned[i] ? 0 : -normal;
            context.Highest[i] = context.Pinned[i] ? 0 : normal;
            if (worth[i] is not double w || residual[i] is not double r) continue;
            double kind = Math.Max(w - r, -0.9);
            KindWorth[i] = kind;
            if (context.Pinned[i]) continue;

            // The map's gap to its kind (log), shrunk within its noise
            double gap = Math.Log((1 + w) / (1 + kind));
            double noise = NoiseDeadZone * NoisePerScore / Math.Sqrt(Math.Max(evidence[i], 1));
            gap *= gap * gap / (gap * gap + noise * noise);

            // Overpaying low star maps keep part of it, and are nerfed less. 1 up to LowStarStart stars, 0 from LowStarEnd
            double low = Math.Clamp((LowStarEnd - context.Unweighted.Maps[i].Stars) / (LowStarEnd - LowStarStart), 0, 1);
            if (gap > 0) gap = Math.Max(gap - LowStarTolerance * low, 0);
            double bound = normal + (large - normal) * Math.Clamp((Math.Abs(gap) - LargeGapFrom) / (LargeGapFull - LargeGapFrom), 0, 1);
            if (gap > 0) bound += (lowStar - bound) * low;
            context.Lowest[i] = -bound;
            context.Highest[i] = bound;

            // Not past the worth limit: a map already past it isn't pushed further
            double target = Math.Exp(Math.Log(1 + w) - Applied * gap) - 1;
            Worth[i] = Math.Clamp(target, Math.Min(w, -WorthLimit), Math.Max(w, WorthLimit));
        }
        Has = Worth.Select(t => t != null).ToArray();
    }

    // How far these maps' worth is from the targets (root mean square): what the fit minimizes
    public double Distance(double?[] worth)
    {
        var off = worth.Select((w, i) => w - Worth[i]).Where(d => d != null).Select(d => d!.Value).ToList();
        return off.Count > 0 ? Math.Sqrt(off.Average(d => d * d)) : double.MaxValue;
    }
}
