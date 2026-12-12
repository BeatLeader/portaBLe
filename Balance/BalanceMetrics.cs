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
            WorthSpread = used.Count > 1 ? Math.Sqrt(used.Average(m => worth[m]!.Value * worth[m]!.Value)) : 0,
            Top1000PassShare = sumAll > 0 ? sumPass / sumAll : 0,
            Top1000AccShare = sumAll > 0 ? sumAcc / sumAll : 0,
            Top1000TechShare = sumAll > 0 ? sumTech / sumAll : 0,
            ByType = MapTypes(data, used, worth, shares),
        };
    }

    // OneSaber maps' average worth minus Standard maps' in the same star ranges (each OneSaber map compared with the
    // Standard maps of its own range, so the result doesn't depend on how OneSaber maps are spread over the stars)
    private static double OneSaberGap(ScoreSet data, List<int> oneSaber, List<int> standard, double?[] worth)
    {
        if (oneSaber.Count < MinOneSaberMaps || standard.Count == 0) return 0;
        var standardByBand = standard.GroupBy(m => data.Maps[m].StarBand).ToDictionary(g => g.Key, g => g.Average(m => worth[m]!.Value));
        var gaps = oneSaber
            .Where(m => standardByBand.ContainsKey(data.Maps[m].StarBand))
            .Select(m => worth[m]!.Value - standardByBand[data.Maps[m].StarBand])
            .ToList();
        return gaps.Count > 0 ? gaps.Average() : 0;
    }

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

    public static string Describe(BalanceStats b) => FormattableString.Invariant(
        $"pass slope {b.PassShareSlope:+0.000;-0.000}, tech slope {b.TechShareSlope:+0.000;-0.000}, predicted acc gap {b.PredictedAccGap:+0.000;-0.000}, one saber gap {b.OneSaberGap:+0.000;-0.000}");
}
