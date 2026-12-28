using portaBLe.Refresh;

namespace portaBLe.Balance;

// How balanced the ratings are: whether a map's worth (WorthMeasure) depends on what kind of map it is, and how pp grows with stars
public static class BalanceMetrics
{
    private const int MinOneSaberMaps = 10;   // under: no OneSaber gap

    // worth: each map's, from WorthMeasure.OfMaps. kinds: the ratings that tell what kind of map each is (PpShares) when they
    // differ from data's. The acc reweighter passes its ratings without multipliers, else nerfing a map's acc raises its pass
    // share and the slopes measure the reweighting itself.
    public static BalanceStats Measure(ScoreSet data, Evaluation e, double?[] worth, ScoreSet? kinds = null)
    {
        int mapCount = data.Maps.Length;
        // Maps without a share count as 0
        var shares = PpShares.Of(kinds ?? data).Select(s => s ?? default).ToArray();

        var used = Enumerable.Range(0, mapCount).Where(m => worth[m] != null && data.Maps[m].Leaderboard.PredictedAcc > 0).ToList();
        double Slope(Func<int, double> x) => Statistics.RegressionSlope(used.Select(x).ToList(), used.Select(m => worth[m]!.Value).ToList());

        var oneSaber = used.Where(m => data.Maps[m].IsOneSaber).ToList();
        var standard = used.Where(m => data.Maps[m].IsStandard).ToList();

        // Where today's top 1000 (by this candidate's ranking) get their weighted pp from
        double sumPass = 0, sumAcc = 0, sumTech = 0;
        for (int p = 0; p < data.PlayerCount; p++)
        {
            if (e.PlayerRank[p] > 1000) continue;
            foreach (var s in data.PlayerScores[p])
            {
                sumPass += e.PassPp[s] * e.Weight[s];
                sumAcc += e.AccPp[s] * e.Weight[s];
                sumTech += e.TechPp[s] * e.Weight[s];
            }
        }
        double sumAll = sumPass + sumAcc + sumTech;

        return new BalanceStats
        {
            Maps = used.Count,
            PassShareSlope = Slope(m => shares[m].Pass * 10),
            AccShareSlope = Slope(m => shares[m].Acc * 10),
            TechShareSlope = Slope(m => shares[m].Tech * 10),
            PredictedAccSlope = Slope(m => data.Maps[m].Leaderboard.PredictedAcc * 100),
            PredictedAccGap = QuintileGap(used, m => data.Maps[m].Leaderboard.PredictedAcc, worth),
            PassShareGap = QuintileGap(used, m => shares[m].Pass, worth),
            TechShareGap = QuintileGap(used, m => shares[m].Tech, worth),
            OneSaberMaps = oneSaber.Count,
            OneSaberGap = OneSaberGap(data, oneSaber, standard, worth),
            HighEbpmMaps = used.Count(m => data.Maps[m].Leaderboard.PeakEbpm >= HighEbpm),
            HighEbpmGap = BandGap(data, used.Where(m => data.Maps[m].Leaderboard.PeakEbpm >= HighEbpm).ToList(),
                used.Where(m => data.Maps[m].Leaderboard.PeakEbpm < HighEbpm).ToList(), worth, MinHighEbpmMaps),
            WorthSpread = used.Count > 1 ? Math.Sqrt(used.Average(m => worth[m]!.Value * worth[m]!.Value)) : 0,
            Top1000PassShare = sumAll > 0 ? sumPass / sumAll : 0,
            Top1000AccShare = sumAll > 0 ? sumAcc / sumAll : 0,
            Top1000TechShare = sumAll > 0 ? sumTech / sumAll : 0,
            ByType = MapTypes(data, used, worth, shares),
        };
    }

    // OneSaber maps' average worth minus Standard maps' in the same star ranges
    private static double OneSaberGap(ScoreSet data, List<int> oneSaber, List<int> standard, double?[] worth) =>
        BandGap(data, oneSaber, standard, worth, MinOneSaberMaps);

    // Speed maps: peak ebpm from which a map counts as one (AccRating.HighEbpmSlope's target), and how many it takes
    public const double HighEbpm = 400;
    private const int MinHighEbpmMaps = 10;

    // The maps' average worth minus the others' in the same star ranges (each map compared with the others of its own range, so
    // the result doesn't depend on how the maps are spread over the stars). 0 under minMaps maps.
    private static double BandGap(ScoreSet data, List<int> maps, List<int> others, double?[] worth, int minMaps)
    {
        if (maps.Count < minMaps || others.Count == 0) return 0;
        var othersByBand = others.GroupBy(m => data.Maps[m].StarBand).ToDictionary(g => g.Key, g => g.Average(m => worth[m]!.Value));
        var gaps = maps
            .Where(m => othersByBand.ContainsKey(data.Maps[m].StarBand))
            .Select(m => worth[m]!.Value - othersByBand[data.Maps[m].StarBand])
            .ToList();
        return gaps.Count > 0 ? gaps.Average() : 0;
    }

    // ---- Acc shortfall ----------------------------------------------------------------------------------------------------------

    // Worth compares each map with maps of its stars, so it can't see what all the maps of a star range share. This checks the
    // acc rating's input against scores instead: each map's top 10 nomod accuracies minus the effective acc its acc rating uses
    // (AccRating.EffectiveAcc, with the candidate's ebpm slope), in points. Top players fall a bit short of the prediction
    // everywhere (the acc offset absorbs it); where they fall further short, the map pays everyone less than its stars say.
    // A group of maps whose median is off the overall one by more than ShortfallTolerance points is an inconsistency.
    public static double ShortfallTolerance { get; set; } = 0.25;
    private const int ShortfallTop = 10;
    private const int MinShortfallMaps = 8;

    public static AccShortfall Shortfall(ScoreSet data, RatingConstants constants)
    {
        var values = new List<(int Map, double Gap)>();
        var top = new List<float>();
        for (int m = 0; m < data.Maps.Length; m++)
        {
            var lb = data.Maps[m].Leaderboard;
            if (!(lb.PredictedAcc > 0 && lb.PredictedAcc < 1)) continue;
            top.Clear();
            foreach (var s in data.Maps[m].Scores)
            {
                if (data.ScoreModifiers[s].Length == 0 && data.ScoreAcc[s] > 0 && data.ScoreAcc[s] <= 1) top.Add(data.ScoreAcc[s]);
            }
            if (top.Count < ShortfallTop) continue;
            top.Sort();
            double mean = 0;
            for (int i = top.Count - ShortfallTop; i < top.Count; i++) mean += top[i];
            mean /= ShortfallTop;
            double effective = RatingAPI.Ratings.AccRating.EffectiveAcc(lb.PredictedAcc, lb.PassRating, lb.HitDistance, lb.PeakEbpm,
                constants.EbpmSlope, lb.TechRating, null, data.Maps[m].IsOneSaber);
            values.Add((m, (mean - effective) * 100));
        }

        double median = Statistics.Median(values.Select(v => v.Gap));
        var result = new AccShortfall { Maps = values.Count, Median = median };
        List<ShortfallGroup> Groups(Func<int, double> feature, double[] cuts, string unit, string format)
        {
            var groups = new List<ShortfallGroup>();
            for (int i = 0; i <= cuts.Length; i++)
            {
                double low = i == 0 ? double.NegativeInfinity : cuts[i - 1], high = i == cuts.Length ? double.PositiveInfinity : cuts[i];
                var gaps = values.Where(v => feature(v.Map) >= low && feature(v.Map) < high).Select(v => v.Gap).ToList();
                if (gaps.Count == 0) continue;
                string name = i == 0 ? $"under {cuts[0].ToString(format)}{unit}"
                    : i == cuts.Length ? $"{low.ToString(format)}{unit}+"
                    : $"{low.ToString(format)}-{high.ToString(format)}{unit}";
                double groupMedian = Statistics.Median(gaps);
                groups.Add(new ShortfallGroup { Name = name, Maps = gaps.Count, Median = groupMedian, Mean = gaps.Average(), Offset = groupMedian - median });
            }
            return groups;
        }
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string F(double v, string format) => v.ToString(format, invariant);
        result.ByStars = Groups(m => data.Maps[m].Stars, Enumerable.Range(1, StarRanges.Count - 1).Select(i => i * StarRanges.Width).ToArray(), "*", "0.#")
            .Where(g => g.Maps > 0).ToList();
        result.ByPeakEbpm = Groups(m => data.Maps[m].Leaderboard.PeakEbpm, new double[] { 300, 350, 400, 450, 500 }, " ebpm", "0");
        result.ByPass = Groups(m => data.Maps[m].Leaderboard.PassRating, new double[] { 10, 12, 13, 14, 15 }, " pass", "0");
        result.ByPredictedAcc = Groups(m => data.Maps[m].Leaderboard.PredictedAcc * 100, new double[] { 96, 96.5, 97, 97.5, 98, 98.5, 99 }, "%", "0.0#");
        foreach (var (kind, groups) in new[] { ("stars", result.ByStars), ("peak ebpm", result.ByPeakEbpm), ("pass", result.ByPass), ("predicted acc", result.ByPredictedAcc) })
        {
            foreach (var g in groups.Where(g => g.Maps >= MinShortfallMaps && Math.Abs(g.Offset) > ShortfallTolerance))
            {
                result.Inconsistencies.Add($"{kind} {g.Name} ({g.Maps} maps): top 10 {F(g.Median, "+0.00;-0.00")} points vs the effective acc, " +
                    $"{F(g.Offset, "+0.00;-0.00")} off the {F(median, "+0.00;-0.00")} of all maps");
            }
        }
        return result;
    }

    public static string Describe(AccShortfall s) => s.Inconsistencies.Count == 0
        ? FormattableString.Invariant($"acc shortfall consistent ({s.Maps} maps, median {s.Median:+0.00;-0.00} points, tolerance {ShortfallTolerance})")
        : FormattableString.Invariant($"acc shortfall: {s.Inconsistencies.Count} inconsistencies (median {s.Median:+0.00;-0.00} points):") + Environment.NewLine +
          string.Join(Environment.NewLine, s.Inconsistencies.Select(i => "  " + i));

    // Worth of the top 20% of maps by a feature minus the bottom 20%
    private static double QuintileGap(List<int> used, Func<int, double> feature, double?[] worth)
    {
        if (used.Count < 25) return 0;
        var ordered = used.OrderBy(feature).ToList();
        int n = ordered.Count / 5;
        return ordered.Skip(ordered.Count - n).Average(m => worth[m]!.Value) - ordered.Take(n).Average(m => worth[m]!.Value);
    }

    private static List<MapTypeWorth> MapTypes(ScoreSet data, List<int> used, double?[] worth, PpShares[] shares)
    {
        double Cut(Func<int, double> feature, double q)
        {
            var sorted = used.Select(feature).OrderBy(v => v).ToList();
            return sorted.Count > 0 ? sorted[Math.Clamp((int)(q * (sorted.Count - 1)), 0, sorted.Count - 1)] : 0;
        }
        double accHigh = Cut(m => shares[m].Acc, 0.8), accLow = Cut(m => shares[m].Acc, 0.2);
        double techHigh = Cut(m => shares[m].Tech, 0.8), techLow = Cut(m => shares[m].Tech, 0.2);
        double passHigh = Cut(m => shares[m].Pass, 0.8), passLow = Cut(m => shares[m].Pass, 0.2);
        double predHigh = Cut(m => data.Maps[m].Leaderboard.PredictedAcc, 0.8), predLow = Cut(m => data.Maps[m].Leaderboard.PredictedAcc, 0.2);
        double passTop = Cut(m => data.Maps[m].Leaderboard.PassRating, 0.95);
        var types = new List<(string Name, Func<int, bool> Match)>
        {
            (FormattableString.Invariant($"Most acc-heavy 20% (acc pp share {accHigh:P0}+)"), m => shares[m].Acc >= accHigh),
            (FormattableString.Invariant($"Least acc-heavy 20% (acc pp share under {accLow:P0})"), m => shares[m].Acc <= accLow),
            (FormattableString.Invariant($"Most pass-heavy 20% (pass pp share {passHigh:P0}+)"), m => shares[m].Pass >= passHigh),
            (FormattableString.Invariant($"Least pass-heavy 20% (pass pp share under {passLow:P0})"), m => shares[m].Pass <= passLow),
            (FormattableString.Invariant($"Most tech-heavy 20% (tech pp share {techHigh:P0}+)"), m => shares[m].Tech >= techHigh),
            (FormattableString.Invariant($"Least tech-heavy 20% (tech pp share under {techLow:P0})"), m => shares[m].Tech <= techLow),
            (FormattableString.Invariant($"Highest predicted acc 20% ({predHigh:P1}+)"), m => data.Maps[m].Leaderboard.PredictedAcc >= predHigh),
            (FormattableString.Invariant($"Lowest predicted acc 20% (under {predLow:P1})"), m => data.Maps[m].Leaderboard.PredictedAcc <= predLow),
            (FormattableString.Invariant($"Highest pass 5% (pass {passTop:0.#}+)"), m => data.Maps[m].Leaderboard.PassRating >= passTop),
            ("OneSaber", m => data.Maps[m].IsOneSaber),
        };
        return types.Select(t =>
        {
            var maps = used.Where(t.Match).ToList();
            return new MapTypeWorth { Type = t.Name, Maps = maps.Count, Worth = maps.Count > 0 ? maps.Average(m => worth[m]!.Value) : 0 };
        }).ToList();
    }

    // Every star range's typical pp. reference: the evaluation whose top 100 players count. bandMeans: WorthMeasure.OfMaps'
    public static List<BandPoint> Bands(ScoreSet data, Evaluation e, Evaluation reference, double[] bandMeans)
    {
        var topPlayerPp = new List<double>[StarRanges.Count];
        for (int b = 0; b < StarRanges.Count; b++) topPlayerPp[b] = new List<double>();
        for (int s = 0; s < data.ScoreMap.Length; s++)
        {
            if (reference.PlayerRank[data.ScorePlayer[s]] <= 100) topPlayerPp[data.Maps[data.ScoreMap[s]].StarBand].Add(e.Pp[s]);
        }

        var bands = new List<BandPoint>();
        for (int b = 0; b < StarRanges.Count; b++)
        {
            var maps = Enumerable.Range(0, data.Maps.Length).Where(m => data.Maps[m].StarBand == b).ToList();
            var atPredicted = maps
                .Select(m => data.Maps[m].Leaderboard)
                .Where(lb => lb.PredictedAcc > 0 && lb.PredictedAcc < 1)
                .Select(lb => (double)RatingMath.PpAtPredicted(lb).Pp)
                .ToList();
            var best = maps.Where(m => data.Maps[m].Scores.Length > 0).Select(m => (double)data.Maps[m].Scores.Max(s => e.Pp[s])).ToList();
            bands.Add(new BandPoint
            {
                Band = StarRanges.NameOf(b),
                Maps = maps.Count,
                MegametricMean = bandMeans[b],
                PpAtPredicted = Statistics.Median(atPredicted),
                TopPlayersMedianPp = Statistics.Median(topPlayerPp[b]),
                TopPlayersScores = topPlayerPp[b].Count,
                BestPpMedian = Statistics.Median(best),
                Maps700 = best.Count(v => v >= 700),
                Share700 = best.Count > 0 ? best.Count(v => v >= 700) / (double)best.Count : 0,
            });
        }
        return bands;
    }

    // The ranking and how pp grows with stars, against the reference evaluation
    public static BalanceSummary Summarize(ScoreSet data, Evaluation e, Evaluation reference)
    {
        var sorted = e.PlayerPp.OrderByDescending(v => v).ToArray();
        double At(int i) => i < sorted.Length ? sorted[i] : 0;

        // Star ranges where the top 100 players' median pp drops compared with the range below
        var bands = Bands(data, e, reference, new double[StarRanges.Count]);
        int inversions = 0, ppInversions = 0;
        double? previous = null, previousAt = null;
        foreach (var band in bands.Where(b => b.TopPlayersScores >= 30))
        {
            if (previous != null && band.TopPlayersMedianPp < previous) inversions++;
            previous = band.TopPlayersMedianPp;
        }
        foreach (var band in bands.Where(b => b.Maps >= 10))
        {
            if (previousAt != null && band.PpAtPredicted < previousAt) ppInversions++;
            previousAt = band.PpAtPredicted;
        }

        var top100 = Enumerable.Range(0, data.PlayerCount).Where(p => reference.PlayerRank[p] <= 100).ToList();
        var withMaps = bands.Select((band, i) => (Band: band, Index: i)).Where(x => x.Band.Maps >= 10).ToList();
        var withPlayers = bands.Select((band, i) => (Band: band, Index: i)).Where(x => x.Band.TopPlayersScores >= 30).ToList();
        var shares = bands.Where(x => x.Maps >= 30).Select(x => x.Share700).ToList();
        double shareMean = shares.Count > 0 ? shares.Average() : 0;
        return new BalanceSummary
        {
            PpPerStarAtPredicted = Statistics.RegressionSlope(withMaps.Select(x => x.Index * StarRanges.Width).ToList(), withMaps.Select(x => x.Band.PpAtPredicted).ToList()),
            PpPerStarTopPlayers = Statistics.RegressionSlope(withPlayers.Select(x => x.Index * StarRanges.Width).ToList(), withPlayers.Select(x => x.Band.TopPlayersMedianPp).ToList()),
            MapsUnder9Stars700 = bands.Take((int)(9 / StarRanges.Width)).Sum(x => x.Maps700),
            Share700Spread = shares.Count > 1 && shareMean > 0 ? Math.Sqrt(shares.Average(v => (v - shareMean) * (v - shareMean))) / shareMean : 0,
            Top1Pp = At(0),
            Top10Pp = At(9),
            Top100Pp = At(99),
            Top1000Pp = At(999),
            RankCorrelationTop1000 = RankCorrelation(reference, e, 1000),
            AverageRankChangeTop100 = top100.Count > 0 ? top100.Average(p => Math.Abs(e.PlayerRank[p] - reference.PlayerRank[p])) : 0,
            ProgressionInversions = inversions,
            PpAtPredictedInversions = ppInversions,
        };
    }

    // Spearman correlation between the reference ranking and the candidate's, for the reference top N
    private static double RankCorrelation(Evaluation reference, Evaluation e, int topN)
    {
        var players = Enumerable.Range(0, reference.PlayerRank.Length).Where(p => reference.PlayerRank[p] <= topN).ToList();
        int n = players.Count;
        if (n < 3) return 1;
        var candidateOrder = players.OrderBy(p => e.PlayerRank[p]).ToList();
        var candidateRank = new Dictionary<int, int>(n);
        for (int i = 0; i < n; i++) candidateRank[candidateOrder[i]] = i + 1;
        double sum = 0;
        foreach (var p in players)
        {
            double d = reference.PlayerRank[p] - candidateRank[p];
            sum += d * d;
        }
        return 1 - 6 * sum / (n * ((double)n * n - 1));
    }

    // Rank bands of the per-band tech slope: first and last rank
    public static readonly (int First, int Last)[] TechRankBands = [(1, 100), (101, 1000), (1001, 10000), (10001, int.MaxValue)];

    // The tech share slope with worth fit on each rank band's players alone (see BalanceStats.TechShareSlopeByRank)
    public static List<RankTechSlope> TechSlopeByRank(ScoreSet data, Evaluation e)
    {
        var shares = PpShares.Of(data).Select(s => s ?? default).ToArray();
        var result = new List<RankTechSlope>();
        foreach (var (first, last) in TechRankBands)
        {
            var players = Enumerable.Range(0, data.PlayerCount).Select(p => e.PlayerRank[p] >= first && e.PlayerRank[p] <= last).ToArray();
            if (!players.Any(x => x)) continue;
            var worth = WorthMeasure.OfMaps(data, e, out _, players);
            var used = Enumerable.Range(0, data.Maps.Length).Where(m => worth[m] != null && data.Maps[m].Leaderboard.PredictedAcc > 0).ToList();
            if (used.Count < 20) continue;
            result.Add(new RankTechSlope
            {
                Ranks = last == int.MaxValue ? $"{first}+" : $"{first}-{last}",
                Maps = used.Count,
                Slope = Statistics.RegressionSlope(used.Select(m => shares[m].Tech * 10).ToList(), used.Select(m => worth[m]!.Value).ToList()),
            });
        }
        return result;
    }

    public static string Describe(BalanceStats b) =>
        $"pass slope {Signed(b.PassShareSlope)}, tech slope {Signed(b.TechShareSlope)}" +
        (b.TechShareSlopeByRank.Count > 0 ? $" (by rank {Signed(b.TechShareSlopeRanked)}: {string.Join(", ", b.TechShareSlopeByRank.Select(r => $"{r.Ranks} {Signed(r.Slope)}"))})" : "") +
        $", predicted acc gap {Signed(b.PredictedAccGap)}, " +
        $"one saber gap {Signed(b.OneSaberGap)}, high ebpm gap {Signed(b.HighEbpmGap)} ({b.HighEbpmMaps} maps)";

    // With its sign, and none when it rounds to 0 (a negative value rounding to 0 printed "-+0.000")
    public static string Signed(double value) => Math.Round(value, 3) == 0
        ? "0.000"
        : value.ToString("+0.000;-0.000", System.Globalization.CultureInfo.InvariantCulture);
}
