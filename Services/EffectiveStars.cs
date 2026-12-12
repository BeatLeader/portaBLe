using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using System.Collections.Concurrent;

namespace portaBLe.Services;

// The scale of the Leaderboard page's breakdown chart: a moment's raw speed, tech or acc becomes the rating of the maps that
// rank the same on that part. A database's curves match the percentiles of the maps' average raw value with those of their
// rating. Stars wouldn't work as the target: on easy maps they're mostly acc, which would lift their speed and tech.
public class EffectiveStars
{
    private const int Percentiles = 100;

    private record CurvePoint(double Raw, double Rating);

    private readonly CurvePoint[] speedCurve, techCurve, accCurve;

    private EffectiveStars(CurvePoint[] speedCurve, CurvePoint[] techCurve, CurvePoint[] accCurve) =>
        (this.speedCurve, this.techCurve, this.accCurve) = (speedCurve, techCurve, accCurve);

    // rating: what the values average to, the curve only giving their shape over time
    public double[] Speed(double[] raw, double rating) => Scaled(speedCurve, raw, rating);
    public double[] Tech(double[] raw, double rating) => Scaled(techCurve, raw, rating);
    public double[] Acc(double[] raw, double rating) => Scaled(accCurve, raw, rating);

    private static double[] Scaled(CurvePoint[] curve, double[] raw, double rating)
    {
        var values = raw.Select(v => ValueAt(curve, v)).ToArray();
        double mean = values.DefaultIfEmpty().Average();
        return values.Select(v => mean > 0 ? Math.Round(v / mean * rating, 3) : 0).ToArray();
    }

    // Straight lines from 0 through the points, then on with the slope of the top 5%
    private static double ValueAt(CurvePoint[] curve, double raw)
    {
        if (curve.Length == 0 || raw <= 0) return 0;
        var from = new CurvePoint(0, 0);
        foreach (var to in curve)
        {
            if (raw <= to.Raw) return from.Rating + (to.Rating - from.Rating) * (raw - from.Raw) / (to.Raw - from.Raw);
            from = to;
        }
        var topStart = curve[Math.Max(0, curve.Length - 1 - Percentiles / 20)];
        double slope = from.Raw > topStart.Raw ? (from.Rating - topStart.Rating) / (from.Raw - topStart.Raw) : 0;
        return from.Rating + slope * (raw - from.Raw);
    }

    private static readonly ConcurrentDictionary<string, Lazy<Task<EffectiveStars>>> byDatabase = new();

    // A database's curves, fitted once
    public static Task<EffectiveStars> ForDatabaseAsync(string database, Func<AppContext> openDatabase) =>
        byDatabase.GetOrAdd(database, _ => new Lazy<Task<EffectiveStars>>(() => Fit(openDatabase))).Value;

    private static async Task<EffectiveStars> Fit(Func<AppContext> openDatabase)
    {
        using var context = openDatabase();
        var maps = await context.Leaderboards.AsNoTracking().Where(l => l.Stars > 0)
            .Select(l => new { l.Id, l.PassRating, l.TechRating, l.AccRating }).ToDictionaryAsync(l => l.Id);
        List<double> speeds = new(), techs = new(), accs = new(), passRatings = new(), techRatings = new(), accRatings = new();
        await foreach (var breakdown in context.LeaderboardBreakdowns.AsNoTracking().Where(b => b.Id.EndsWith("/none")).AsAsyncEnumerable())
        {
            if (!maps.TryGetValue(breakdown.Id[..breakdown.Id.LastIndexOf('/')], out var map) || breakdown.Speed.Length == 0) continue;
            speeds.Add(MeanOf(breakdown.Speed, breakdown.SpeedMax));
            techs.Add(MeanOf(breakdown.Tech, breakdown.TechMax));
            accs.Add(MeanOf(breakdown.Acc, breakdown.AccMax));
            passRatings.Add(map.PassRating);
            techRatings.Add(map.TechRating);
            accRatings.Add(map.AccRating);
        }
        return new EffectiveStars(MatchPercentiles(speeds, passRatings), MatchPercentiles(techs, techRatings), MatchPercentiles(accs, accRatings));
    }

    private static double MeanOf(byte[] series, float max) => series.Average(b => (double)b) / 255 * max;

    private static CurvePoint[] MatchPercentiles(List<double> raw, List<double> ratings)
    {
        raw.Sort();
        ratings.Sort();
        var curve = new List<CurvePoint>();
        for (int percentile = 0; percentile <= Percentiles && raw.Count > 0; percentile++)
        {
            int i = percentile * (raw.Count - 1) / Percentiles;
            if (raw[i] > (curve.Count == 0 ? 0 : curve[^1].Raw)) curve.Add(new CurvePoint(raw[i], ratings[i]));
        }
        return curve.ToArray();
    }
}
