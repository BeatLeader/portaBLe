using portaBLe.Refresh;
using RatingAPI.Pp;

namespace portaBLe.Balance;

// A map's worth: how much it pays players (PlayerAdjustedFit) relative to what maps of its stars average, 0 = average, +0.2 =
// 20% more. Map age is removed, because older maps are grinded longer, which the ratings can't fix.
// The balance tuner, the acc reweighter and Leaderboard.Worth use it, on nomod scores. SS / FS / SF scores are items of their own
// (WorthSpeeds); NF scores count in none.
public static class WorthMeasure
{
    // What each fitted value is of its scores' residuals: a quantile (0.5: median), or the mean (0).
    // 0.75: each player's better efforts on the map, what their pp is made of. The mean also follows the long tail of low effort
    // scores, mostly on low star acc maps, which tilts it by note count (long maps over) though top players get no more from them.
    public static double Quantile { get; set; } = 0.75;
    // Map age effect: Gaussian kernel width on the date of each map's first score
    public static double AgeBandwidthDays { get; set; } = 180;
    // Gaussian kernel width (stars) of Reference: narrow enough to follow bends in the value curve, wide enough that a map's
    // position inside its star range doesn't matter
    public static double Bandwidth { get; set; } = 0.2251;
    // Uses the database's stored pp and stars instead of re-scoring with the current pp formula: for databases rated with another
    // formula (old prod's)
    public static bool UseStoredPp { get; set; }

    // How the balance tuner's and acc reweighter's files record it
    public static string Label => Quantile > 0 ? $"PlayerAdjusted P{Math.Round(Math.Min(Quantile, 1) * 100)}" : "PlayerAdjusted";

    // Each map's nomod worth. Null: too few scores, or fewer than 5 maps in its star range. bandMeans: the mean value of each star
    // range. players: only these players' scores (null: everyone's). quantile: instead of Quantile
    public static double?[] OfMaps(ScoreSet data, Evaluation e, out double[] bandMeans, bool[]? players = null, double? quantile = null) =>
        Nomod(OfItems(data, e, out bandMeans, players, quantile));

    // Worth of every item (map and speed modifier), each against nomod maps of its stars
    public static double?[] OfItems(ScoreSet data, Evaluation e, out double[] bandMeans, bool[]? players = null, double? quantile = null)
    {
        int n = WorthSpeeds.Count, mapCount = data.Maps.Length;
        var itemStars = ItemStars(data);
        var values = PlayerAdjustedFit.Fit(data, e, itemStars, quantile ?? Quantile, out _, players);

        // The reference: nomod maps, by star range
        var means = new double[StarRanges.Count];
        var usedBands = new HashSet<int>();
        var used = new List<IGrouping<int, int>>();
        foreach (var band in Enumerable.Range(0, mapCount).Where(m => values[m * n] != null).GroupBy(m => data.Maps[m].StarBand))
        {
            double mean = band.Average(m => values[m * n]!.Value);
            means[band.Key] = mean;
            if (mean <= 0 || band.Count() < 5) continue;
            used.Add(band);
            usedBands.Add(band.Key);
        }
        var points = used.SelectMany(band => band).Select(m => ((double)data.Maps[m].Stars, values[m * n]!.Value)).ToList();

        var worth = new double?[mapCount * n];
        Parallel.For(0, worth.Length, i =>
        {
            if (values[i] is not double v || double.IsNaN(itemStars[i])) return;
            // Nomod: the map's own star range; speed modifiers: the range of their stars
            int band = i % n == 0 ? data.Maps[i / n].StarBand : StarRanges.Of((float)itemStars[i]);
            if (!usedBands.Contains(band)) return;
            double reference = Reference(points, itemStars[i]);
            if (reference > 0) worth[i] = v / reference - 1;
        });
        RemoveMapAge(data, worth);
        bandMeans = means;
        return worth;
    }

    // How many scores each map's nomod worth rests on
    public static int[] Evidence(ScoreSet data, Evaluation e, bool[]? players = null)
    {
        PlayerAdjustedFit.Fit(data, e, ItemStars(data), Quantile, out var counts, players);
        return Nomod(counts);
    }

    private static T[] Nomod<T>(T[] items) => Enumerable.Range(0, items.Length / WorthSpeeds.Count).Select(m => items[m * WorthSpeeds.Count]).ToArray();

    // Stars of every item: the map's, then its SS / FS / SF ratings' (NaN without them)
    private static double[] ItemStars(ScoreSet data)
    {
        int n = WorthSpeeds.Count;
        var stars = new double[data.Maps.Length * n];
        Parallel.For(0, data.Maps.Length, m =>
        {
            var lb = data.Maps[m].Leaderboard;
            stars[m * n] = data.Maps[m].Stars;
            for (int k = 1; k < n; k++)
            {
                if (data.StoredPp.Length > 0)
                {
                    float stored = lb.ModifiersRating == null ? 0 : WorthSpeeds.Names[k] switch
                    {
                        "SS" => lb.ModifiersRating.SSStars,
                        "FS" => lb.ModifiersRating.FSStars,
                        "SF" => lb.ModifiersRating.SFStars,
                        _ => 0,
                    };
                    stars[m * n + k] = stored > 0 ? stored : double.NaN;
                    continue;
                }
                var ratings = lb.ModifiersRating == null ? null : RatingMath.SpeedRatings(lb.ModifiersRating, WorthSpeeds.Names[k], lb.Curve);
                stars[m * n + k] = ratings is MapRatings r ? PpCalculator.ToStars(r) : double.NaN;
            }
        });
        return stars;
    }

    // The worth of every item against nomod maps first played around the same time (AgeBandwidthDays)
    private static void RemoveMapAge(ScoreSet data, double?[] worth)
    {
        int n = WorthSpeeds.Count;
        var first = new double[data.Maps.Length];
        for (int m = 0; m < first.Length; m++) first[m] = data.Maps[m].Scores.Length > 0 ? data.Maps[m].Scores.Min(s => data.ScoreTime[s]) : 0;
        var withWorth = Enumerable.Range(0, data.Maps.Length).Where(m => worth[m * n] != null).ToArray();
        var needed = Enumerable.Range(0, data.Maps.Length).Where(m => Enumerable.Range(0, n).Any(k => worth[m * n + k] != null)).ToArray();
        double h = AgeBandwidthDays * 86400;
        var reference = new double[data.Maps.Length];
        Parallel.ForEach(needed, m =>
        {
            double sw = 0, sy = 0;
            foreach (var o in withWorth)
            {
                double d = first[o] - first[m];
                if (Math.Abs(d) > 4 * h) continue;
                double w = Math.Exp(-0.5 * d * d / (h * h));
                sw += w; sy += w * worth[o * n]!.Value;
            }
            reference[m] = sw > 0 ? sy / sw : 0;
        });
        for (int i = 0; i < worth.Length; i++) if (worth[i] is double v) worth[i] = (1 + v) / (1 + reference[i / n]) - 1;
    }

    // What maps of these stars average: a local linear fit of value on stars (Gaussian kernel of Bandwidth). A smooth reference
    // rather than per-range averages, so maps near a range boundary aren't compared with the next range all at once.
    public static double Reference(IReadOnlyList<(double Stars, double Value)> points, double stars)
    {
        double h = Bandwidth;
        double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
        foreach (var (x, y) in points)
        {
            double d = x - stars;
            if (Math.Abs(d) > 4 * h) continue;
            double w = Math.Exp(-0.5 * d * d / (h * h));
            sw += w; sx += w * d; sy += w * y; sxx += w * d * d; sxy += w * d * y;
        }
        if (sw <= 0) return 0;
        double det = sw * sxx - sx * sx;
        double local = det > 1e-9 * sw * sw ? (sy * sxx - sx * sxy) / det : sy / sw;
        return local > 0 ? local : sy / sw;
    }
}
