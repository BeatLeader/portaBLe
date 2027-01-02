namespace portaBLe.Balance;

// How much each map pays the same players compared with their other maps at their level, independent of who plays it:
//   log pp = skill(player, half year) + generosity(map) + distance(map stars - player level)
// docs/worth.md tells why each part is there.
public static class PlayerAdjustedFit
{
    // How far above the player's level a map may be (stars). Maps under the level all count.
    public static double Margin { get; set; } = 0.4498;
    // The player's level: the stars of the Hardest-th hardest map among their TopPlays best scores
    public static int TopPlays { get; set; } = 50;
    public static int Hardest { get; set; } = 5;
    // Width of the distance term's steps (stars)
    public static double DistanceBin { get; set; } = 0.4498;
    public static int PeriodDays { get; set; } = 182;
    // Maps above every level but a few players' had almost no scores in range, so no worth, and the acc reweighter kept them at
    // x1 (4 of the 6 maps of 15+ stars, G4M3-0V3R ExpertPlus among them). The fit reads a map's stars as at most the level of the
    // CeilingPlayers-th highest player + Margin: those maps count for the best players, as maps at that ceiling. 30 left 3 of
    // the 21 maps of 14+ stars without a worth, 100 one (Parallel Universe Shifter, 32 scores). 0 = off.
    public static int CeilingPlayers { get; set; } = 100;

    private const int MinPlays = 75;   // ranked plays of a player
    private const int MinPlayerScores = 30;   // in-range scores of a player
    private const int MinPeriodScores = 10;   // in-range scores of a player in a half year
    private const int MinItemScores = 20;   // in-range scores of an item
    private const int Iterations = 30;

    // The scores the fit uses, as parallel arrays. A group is a player in a half year, an item a map with a speed modifier
    // (WorthSpeeds), a bin a range of distances to the player's level.
    private sealed record Observations(double[] LogPp, int[] Group, int[] Item, int[] Bin, int GroupCount, int BinCount, int ReferenceBin);

    // Generosity of every item (e^its term, the median nomod map 1), each at its own stars (WorthMeasure.ItemStars). Null with
    // fewer than MinItemScores scores in range (half with players). NF scores are left out.
    // quantile: WorthMeasure.Quantile. counts: the scores each value is fitted on (0 when null). players: only these players'
    // scores (null: everyone's)
    public static double?[] Fit(ScoreSet data, Evaluation e, double[] itemStars, double quantile, out int[] counts, bool[]? players = null)
    {
        int itemCount = data.Maps.Length * WorthSpeeds.Count;
        var observations = Observe(data, e, itemStars, players);
        double[] generosity = FitGenerosity(observations, itemCount, quantile);

        var scoreCounts = new int[itemCount];
        foreach (int item in observations.Item) scoreCounts[item]++;
        counts = scoreCounts;

        var values = new double?[itemCount];
        var fitted = Enumerable.Range(0, itemCount).Where(i => scoreCounts[i] > 0).ToList();
        var nomod = fitted.Where(i => i % WorthSpeeds.Count == 0).Select(i => generosity[i]).OrderBy(v => v).ToArray();
        if (nomod.Length == 0) return values;
        double median = nomod[nomod.Length / 2];
        foreach (int i in fitted) values[i] = Math.Exp(generosity[i] - median);
        return values;
    }

    private static Observations Observe(ScoreSet data, Evaluation e, double[] itemStars, bool[]? players)
    {
        var levels = Levels(data, e, itemStars);
        itemStars = Capped(data, itemStars, levels);
        var (scores, scoreGroups, groupCount) = GroupByHalfYear(data, ScoresInRange(data, e, itemStars, levels, players));

        // Groups with too few scores, then items with too few, are left out
        var groupScores = new int[groupCount];
        foreach (int group in scoreGroups) groupScores[group]++;
        var itemScores = new int[itemStars.Length];
        for (int i = 0; i < scores.Count; i++)
            if (groupScores[scoreGroups[i]] >= MinPeriodScores) itemScores[data.ItemOf(scores[i])]++;
        int minItemScores = players == null ? MinItemScores : MinItemScores / 2;
        int[] kept = Enumerable.Range(0, scores.Count)
            .Where(i => groupScores[scoreGroups[i]] >= MinPeriodScores && itemScores[data.ItemOf(scores[i])] >= minItemScores).ToArray();

        var logPp = new double[kept.Length];
        var items = new int[kept.Length];
        var groups = new int[kept.Length];
        var bins = new int[kept.Length];
        Parallel.For(0, kept.Length, k =>
        {
            int score = scores[kept[k]];
            logPp[k] = Math.Log(e.Pp[score]);
            items[k] = data.ItemOf(score);
            groups[k] = scoreGroups[kept[k]];
            bins[k] = (int)Math.Floor((itemStars[items[k]] - levels[data.ScorePlayer[score]]) / DistanceBin);
        });

        // Bins are numbered from the lowest. The reference is the one just above the player's level.
        int lowestBin = kept.Length > 0 ? bins.Min() : 0;
        int binCount = kept.Length > 0 ? bins.Max() - lowestBin + 1 : 1;
        for (int k = 0; k < bins.Length; k++) bins[k] -= lowestBin;
        return new Observations(logPp, groups, items, bins, groupCount, binCount, -lowestBin);
    }

    // Each player's scores on maps that aren't far above their level, null for players with too few
    private static int[]?[] ScoresInRange(ScoreSet data, Evaluation e, double[] itemStars, double[] levels, bool[]? players)
    {
        var inRange = new int[]?[data.PlayerCount];
        Parallel.For(0, data.PlayerCount, player =>
        {
            if ((players != null && !players[player]) || data.PlayerScores[player].Length <= MinPlays) return;
            int[] scores = data.PlayerScores[player]
                .Where(s => data.ScoreSpeed[s] >= 0 && e.Pp[s] > 0 && itemStars[data.ItemOf(s)] <= levels[player] + Margin).ToArray();
            if (scores.Length >= MinPlayerScores) inRange[player] = scores;
        });
        return inRange;
    }

    // All the scores in player order, with the group of each (numbered by first appearance)
    private static (List<int> Scores, List<int> Groups, int GroupCount) GroupByHalfYear(ScoreSet data, int[]?[] playerScores)
    {
        var scores = new List<int>();
        var groups = new List<int>();
        int groupCount = 0;
        long firstTime = data.ScoreTime.Length > 0 ? data.ScoreTime.Min() : 0;
        long period = PeriodDays * 86400L;

        var playerGroups = new Dictionary<long, int>();
        foreach (var ofPlayer in playerScores)
        {
            if (ofPlayer == null) continue;
            playerGroups.Clear();
            foreach (int score in ofPlayer)
            {
                long halfYear = (data.ScoreTime[score] - firstTime) / period;
                if (!playerGroups.TryGetValue(halfYear, out int group)) playerGroups[halfYear] = group = groupCount++;
                scores.Add(score);
                groups.Add(group);
            }
        }
        return (scores, groups, groupCount);
    }

    // Alternates between the skills, the generosities and the distance terms, each fitted with the two others fixed
    private static double[] FitGenerosity(Observations observations, int itemCount, double quantile)
    {
        var (logPp, group, item, bin, groupCount, binCount, referenceBin) = observations;
        var skill = new double[groupCount];
        var generosity = new double[itemCount];
        var distance = new double[binCount];
        var byGroup = Bucket(group, groupCount);
        var byItem = Bucket(item, itemCount);
        var byBin = Bucket(bin, binCount);
        var residuals = new double[logPp.Length];

        // Sets each term to the center of its scores' residuals. Each term has its own part of residuals, with its scores in their
        // original order, so the parallel sums always give the same result.
        void FitTerm(double[] term, (int[] Start, int[] Order) scores, Func<int, double> residual) => Parallel.For(0, term.Length, t =>
        {
            int start = scores.Start[t], end = scores.Start[t + 1];
            for (int k = start; k < end; k++) residuals[k] = residual(scores.Order[k]);
            term[t] = Center(residuals.AsSpan(start, end - start), quantile);
        });

        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            FitTerm(skill, byGroup, i => logPp[i] - generosity[item[i]] - distance[bin[i]]);
            FitTerm(generosity, byItem, i => logPp[i] - skill[group[i]] - distance[bin[i]]);
            FitTerm(distance, byBin, i => logPp[i] - skill[group[i]] - generosity[item[i]]);

            // The reference bin stays at 0 (the constant moves into the skills on the next iteration)
            double reference = referenceBin >= 0 && referenceBin < binCount ? distance[referenceBin] : 0;
            for (int b = 0; b < binCount; b++) distance[b] -= reference;
        }
        return generosity;
    }

    // Each player's level, with each score at its item's stars
    // The stars the fit reads (CeilingPlayers): capped at the ceiling, from the levels of players with enough plays
    private static double[] Capped(ScoreSet data, double[] itemStars, double[] levels)
    {
        if (CeilingPlayers <= 0) return itemStars;
        var ranked = Enumerable.Range(0, data.PlayerCount).Where(p => data.PlayerScores[p].Length > MinPlays)
            .Select(p => levels[p]).OrderByDescending(l => l).ToArray();
        if (ranked.Length < CeilingPlayers) return itemStars;
        double ceiling = ranked[CeilingPlayers - 1] + Margin;
        return itemStars.Select(stars => double.IsNaN(stars) ? stars : Math.Min(stars, ceiling)).ToArray();
    }

    private static double[] Levels(ScoreSet data, Evaluation e, double[] itemStars)
    {
        var levels = new double[data.PlayerCount];
        Parallel.For(0, data.PlayerCount, player =>
        {
            // The lowest of them for players with fewer than Hardest top plays
            levels[player] = data.PlayerScores[player]
                .Where(s => e.Position[s] < TopPlays && data.ScoreSpeed[s] >= 0)
                .Select(s => itemStars[data.ItemOf(s)])
                .Where(stars => !double.IsNaN(stars))
                .OrderByDescending(stars => stars)
                .Take(Hardest)
                .LastOrDefault();
        });
        return levels;
    }

    // The mean of the values, or their quantile (linear between the two nearest, like numpy's). Reorders them. 0 when empty.
    private static double Center(Span<double> values, double quantile)
    {
        if (values.Length == 0) return 0;
        if (quantile <= 0)
        {
            double sum = 0;
            foreach (var v in values) sum += v;
            return sum / values.Length;
        }
        double position = Math.Min(quantile, 1) * (values.Length - 1);
        int below = (int)position;
        // Selection rather than a sort: this is the fit's hot loop
        double low = Select(values, below);
        if (below + 1 >= values.Length) return low;
        double next = double.MaxValue;
        for (int i = below + 1; i < values.Length; i++) if (values[i] < next) next = values[i];
        return low + (position - below) * (next - low);
    }

    // The k-th smallest of values (0-based); afterwards everything before k is <= it and everything after is >= it
    private static double Select(Span<double> values, int k)
    {
        int left = 0, right = values.Length - 1;
        while (right > left)
        {
            // Median of three as the pivot, then a Hoare partition
            int mid = left + (right - left) / 2;
            if (values[mid] < values[left]) (values[mid], values[left]) = (values[left], values[mid]);
            if (values[right] < values[left]) (values[right], values[left]) = (values[left], values[right]);
            if (values[right] < values[mid]) (values[right], values[mid]) = (values[mid], values[right]);
            double pivot = values[mid];
            int i = left, j = right;
            while (i <= j)
            {
                while (values[i] < pivot) i++;
                while (values[j] > pivot) j--;
                if (i <= j) { (values[i], values[j]) = (values[j], values[i]); i++; j--; }
            }
            if (k <= j) right = j;
            else if (k >= i) left = i;
            else return values[k];
        }
        return values[k];
    }

    // Indices of the entries of each key, in their original order: Order[Start[key]..Start[key + 1]]
    private static (int[] Start, int[] Order) Bucket(int[] key, int keyCount)
    {
        var start = new int[keyCount + 1];
        foreach (var k in key) start[k + 1]++;
        for (int k = 0; k < keyCount; k++) start[k + 1] += start[k];
        var next = (int[])start.Clone();
        var order = new int[key.Length];
        for (int i = 0; i < key.Length; i++) order[next[key[i]]++] = i;
        return (start, order);
    }
}
