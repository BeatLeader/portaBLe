namespace portaBLe.Refresh.Leaderboards;

// Groups maps by kind: star range, then low / middle / high pass and tech pp share
public static class MapKinds
{
    private const int MinMaps = 15;   // smaller kinds become one per star range
    private const int LastStarRange = 13;
    private const int MergedOffset = 1000;

    // -1: no shares
    public static int[] Of(double[] stars, (double Pass, double Tech)?[] shares)
    {
        var known = shares.Where(s => s != null).Select(s => s!.Value).ToList();
        if (known.Count == 0) return stars.Select(_ => -1).ToArray();

        var passThird = ThirdOf(known.Select(s => s.Pass));
        var techThird = ThirdOf(known.Select(s => s.Tech));
        var kinds = stars.Select((s, i) => shares[i] is var (pass, tech) ? Math.Min((int)s, LastStarRange) * 9 + passThird(pass) * 3 + techThird(tech) : -1).ToArray();

        var counts = kinds.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        return kinds.Select(kind => kind >= 0 && counts[kind] < MinMaps ? MergedOffset + kind / 9 : kind).ToArray();
    }

    // Which third of these values a value falls in: 0, 1 or 2
    private static Func<double, int> ThirdOf(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        double first = sorted[(int)(1 / 3.0 * (sorted.Count - 1))], second = sorted[(int)(2 / 3.0 * (sorted.Count - 1))];
        return value => value < first ? 0 : value < second ? 1 : 2;
    }
}
