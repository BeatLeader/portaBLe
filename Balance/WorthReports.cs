namespace portaBLe.Balance;

// The worth of a database as it is, ratings and scores
public static class WorthReports
{
    // Each leaderboard's worth per speed modifier (WorthSpeeds: nomod, SS, FS, SF)
    public static async Task<Dictionary<string, float?[]>> OfLeaderboards(AppContext dbContext)
    {
        var data = await ScoreSet.LoadWithStars(dbContext);
        var worth = WorthMeasure.OfItems(data, Evaluation.Of(data), out _);
        int n = WorthSpeeds.Count;
        return Enumerable.Range(0, data.Maps.Length).ToDictionary(i => data.Maps[i].Leaderboard.Id,
            i => Enumerable.Range(0, n).Select(k => (float?)worth[i * n + k]).ToArray());
    }

    // Each leaderboard's nomod worth at each of these quantiles (WorthMeasure.Quantile)
    public static async Task<Dictionary<string, float?[]>> ByQuantile(AppContext dbContext, double[] quantiles)
    {
        var data = await ScoreSet.LoadWithStars(dbContext);
        var e = Evaluation.Of(data);
        var worth = quantiles.Select(q => WorthMeasure.OfMaps(data, e, out _, quantile: q)).ToArray();
        return Enumerable.Range(0, data.Maps.Length).ToDictionary(i => data.Maps[i].Leaderboard.Id, i => worth.Select(w => (float?)w[i]).ToArray());
    }

    // Prints the worth spread, overall and by star range, and the worth of each kind of map
    public static async Task PrintSpread(AppContext dbContext)
    {
        var data = await ScoreSet.LoadWithStars(dbContext);
        var e = Evaluation.Of(data);
        var worth = WorthMeasure.OfMaps(data, e, out _);
        var balance = BalanceMetrics.Measure(data, e, worth);
        var used = Enumerable.Range(0, data.Maps.Length).Where(m => worth[m] != null && data.Maps[m].Leaderboard.PredictedAcc > 0).ToList();
        string Rms(Func<float, bool> range)
        {
            var band = used.Where(m => range(data.Maps[m].Stars)).ToList();
            return band.Count > 1 ? FormattableString.Invariant($"{Math.Sqrt(band.Average(m => worth[m]!.Value * worth[m]!.Value)):0.0000} ({band.Count})") : "-";
        }
        Console.WriteLine(FormattableString.Invariant(
            $"Worth spread (quantile {WorthMeasure.Quantile:0.##}{(WorthMeasure.UseStoredPp ? ", stored pp" : "")}): {balance.WorthSpread:0.0000} on {balance.Maps} maps; under 5 stars {Rms(s => s < 5)}, 5-8 {Rms(s => s >= 5 && s < 8)}, 8-11 {Rms(s => s >= 8 && s < 11)}, 11+ {Rms(s => s >= 11)}"));
        foreach (var type in balance.ByType)
        {
            Console.WriteLine(FormattableString.Invariant($"  {type.Type}: {type.Maps} maps, worth {type.Worth:+0.0000;-0.0000}"));
        }
    }

    // Prints the worth's measurement noise per score at each of these quantiles (ReweightSettings.NoisePerScore): each map's worth
    // from two random halves of the players, whose difference in log is 2 x noise / sqrt(scores). Robust (1.4826 x the median
    // absolute deviation) over maps, averaged over the splits.
    public static async Task PrintNoise(AppContext dbContext, double[] quantiles, int splits = 3)
    {
        var data = await ScoreSet.LoadWithStars(dbContext);
        var e = Evaluation.Of(data);
        foreach (var q in quantiles)
        {
            var full = WorthMeasure.OfMaps(data, e, out _, quantile: q);
            var evidence = WorthMeasure.Evidence(data, e);
            var perSplit = new List<double>();
            for (int split = 0; split < splits; split++)
            {
                var random = new Random(1000 + split);
                var a = new bool[data.PlayerCount];
                for (int p = 0; p < a.Length; p++) a[p] = random.Next(2) == 0;
                var b = a.Select(x => !x).ToArray();
                var wa = WorthMeasure.OfMaps(data, e, out _, a, q);
                var wb = WorthMeasure.OfMaps(data, e, out _, b, q);
                var est = new List<double>();
                for (int m = 0; m < data.Maps.Length; m++)
                {
                    if (full[m] == null || wa[m] is not double x || wb[m] is not double y || evidence[m] < 40 || x <= -0.99 || y <= -0.99) continue;
                    est.Add((Math.Log(1 + x) - Math.Log(1 + y)) * Math.Sqrt(evidence[m]) / 2);
                }
                est.Sort();
                double median = est[est.Count / 2];
                var dev = est.Select(v => Math.Abs(v - median)).OrderBy(v => v).ToList();
                perSplit.Add(1.4826 * dev[dev.Count / 2]);
            }
            var measured = Enumerable.Range(0, data.Maps.Length).Where(m => full[m] is double w && w > -0.99 && evidence[m] >= 40).ToList();
            var logs = measured.Select(m => Math.Log(1 + full[m]!.Value)).ToList();
            double mean = logs.Average(), spread = Math.Sqrt(logs.Average(v => (v - mean) * (v - mean)));
            double medianEvidence = measured.Select(m => (double)evidence[m]).OrderBy(v => v).ElementAt(measured.Count / 2);
            double noise = perSplit.Average();
            Console.WriteLine(FormattableString.Invariant(
                $"Worth noise, quantile {q:0.##}: NoisePerScore {noise:0.000} (splits {string.Join(" ", perSplit.Select(v => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)))}), median map {noise / Math.Sqrt(medianEvidence):0.0000} at {medianEvidence:0} scores, worth spread {spread:0.0000} ({measured.Count} maps with 40+ scores)"));
        }
    }
}
