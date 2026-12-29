using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// How much a map's worth moves with its multiplier, over ReweightContext.Prior (what its acc pp share explains)
public static class WorthResponse
{
    // Each map's own response, from where its multiplier has taken its worth, relative to the median map's (global): shrunk
    // towards 1 by how little the map moved, and within ResponseRange. 1 for a map that hasn't moved or has no worth.
    public static double[] Measured(ReweightContext context, double[] logM, double?[] worth, double?[] startWorth, out double global)
    {
        int mapCount = logM.Length;
        var ratio = new double?[mapCount];
        for (int i = 0; i < mapCount; i++)
        {
            if (Math.Abs(logM[i]) < 1e-6 || worth[i] is not double w || startWorth[i] is not double w0 || w <= -0.99 || w0 <= -0.99) continue;
            ratio[i] = Math.Log((1 + w) / (1 + w0)) / logM[i] / context.Prior[i];
        }
        var sure = Enumerable.Range(0, mapCount).Where(i => ratio[i] != null && Math.Abs(logM[i]) > ResponseNoise).Select(i => ratio[i]!.Value).OrderBy(v => v).ToList();
        global = sure.Count > 0 ? sure[sure.Count / 2] : 0;
        var relative = Enumerable.Repeat(1.0, mapCount).ToArray();
        if (!(global > 0)) { global = 0; return relative; }
        for (int i = 0; i < mapCount; i++)
        {
            if (ratio[i] is not double r) continue;
            double clamped = Math.Clamp(r / global, 1 / ResponseRange, ResponseRange);
            double weight = logM[i] * logM[i] / (logM[i] * logM[i] + ResponseNoise * ResponseNoise);
            relative[i] = Math.Exp(weight * Math.Log(clamped));
        }
        return relative;
    }

    // How the response depends on stars, before any map has moved: a random change of every map, smoothed over stars.
    // Relative: each map's, over the median map's, at the base stars (the first pass divides its steps by it). BaseOverReal: at the
    // base stars over the real ones. The multipliers stored are scaled by it, so that they move worth at the real stars as the
    // fit did at the base ones (low star maps respond about half as much there).
    public static (double[] Relative, double[] BaseOverReal) ByStars(ReweightContext context)
    {
        int mapCount = context.MapCount;
        var random = new Random(4242);
        var probe = context.Moves.Select(moves => moves ? (random.Next(2) == 0 ? -StarResponseProbe : StarResponseProbe) : 0).ToArray();
        // The mean around each map's stars back at x1 (the median would be one of the two changes)
        probe = LinearAlgebra.Residuals(context.StarFeatures(), probe.Select(v => (double?)v).ToArray(), context.Moves.Select(m => m ? 1.0 : 0.0).ToArray())
            .Select((v, i) => context.Bounded(i, v ?? 0)).ToArray();
        var stars = context.Unweighted.Maps.Select(m => (double)m.Stars).ToArray();

        double[] Smoothed(double?[] worth)
        {
            var used = new List<(double Stars, double Ratio)>();
            for (int i = 0; i < mapCount; i++)
            {
                if (Math.Abs(probe[i]) < 1e-6 || worth[i] is not double w || context.Start.Worth[i] is not double w0 || w <= -0.99 || w0 <= -0.99) continue;
                used.Add((stars[i], Math.Clamp(Math.Log((1 + w) / (1 + w0)) / probe[i] / context.Prior[i], -1, 4)));
            }
            var result = new double[mapCount];
            double h = StarResponseBandwidth;
            Parallel.For(0, mapCount, i =>
            {
                double sw = 0, sy = 0;
                foreach (var (s, r) in used)
                {
                    double d = (s - stars[i]) / h;
                    if (Math.Abs(d) > 4) continue;
                    double w = Math.Exp(-0.5 * d * d);
                    sw += w;
                    sy += w * r;
                }
                result[i] = sw > 0 ? sy / sw : 0;
            });
            return result;
        }
        var atBase = Smoothed(context.Measure(probe, true).Worth);
        var atReal = Smoothed(context.Measure(probe, false).Worth);

        var moved = Enumerable.Range(0, mapCount).Where(i => context.Moves[i]).ToList();
        var sorted = moved.Select(i => atBase[i]).OrderBy(v => v).ToList();
        double median = sorted.Count > 0 ? sorted[sorted.Count / 2] : 0;
        string Table(double[] v) => string.Join(", ", new[] { 1, 3, 5, 7, 9, 11, 12, 13, 14 }.Select(s =>
            FormattableString.Invariant($"{s}* {v[moved.OrderBy(i => Math.Abs(stars[i] - s)).First()]:0.00}")));
        context.Log($"star response (x acc share), base stars: {Table(atBase)}; real stars: {Table(atReal)}");
        return (
            atBase.Select(v => median > 0 && v > 0 ? Math.Clamp(v / median, 1 / ResponseRange, ResponseRange) : 1).ToArray(),
            atBase.Zip(atReal, (b, r) => b > 0 && r > 0 ? Math.Clamp(b / r, 0.5, 2) : 1).ToArray());
    }
}
