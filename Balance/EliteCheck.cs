using portaBLe.Refresh;

namespace portaBLe.Balance;

/// <summary>
/// The star scale (docs/balance-goals.md, goal 6): what the world's best score on each map would pay, from the ratings alone. An
/// "elite" score keeps ErrorRatio of the predicted error: acc = 1 - ErrorRatio x (1 - predicted acc). The best plays in the world
/// keep about 0.6 of it on maps of every stars (G4M3-0V3R 14 stars 0.61, Haru Hisagi 7.6 stars 0.63, Konpeito 8.5 stars 0.60), so
/// maps where it pays more are where the best scores go. Unlike the best real scores, it doesn't depend on how many players and
/// how mature the scores of a map are.
/// - By star range: the median elite pp of nomod Standard maps (and the pp at the predicted acc, what the ratings pay a top player
///   who matches the prediction), against the mean of the 6-13 star ranges' medians. It should be flat from about 6 stars;
///   lower, the easy maps pay less on purpose.
/// - The highest plays, with each one's error ratio against its own (speed modifier's) prediction: the world's best should be about
///   Target pp.
/// </summary>
public static class EliteCheck
{
    public const double ErrorRatio = 0.62;
    public const double Target = 800;
    public const int ReferenceLow = 6, ReferenceHigh = 13;   // star ranges [6, 13)
    private const int TopPlays = 20, TopMaps = 15;

    public record Report(double ErrorRatio, double Reference, List<Band> Bands, List<Play> TopPlays, List<MapRow> TopMaps, int PlaysAboveTarget);

    /// <summary>Medians of the range's maps, in pp; Gap: Elite against the reference (0.05 = 5% more)</summary>
    public record Band(string Name, int Maps, double AtPredicted, double PassTech, double Elite, double EliteP90, double Gap);

    public record Play(string Map, string Difficulty, float Stars, string Modifiers, float Accuracy, float PredictedAcc, double ErrorRatio, float Pp, int Notes);

    public record MapRow(string Id, string Name, string Difficulty, float Stars, float PredictedAcc, int Notes, double AtPredicted, double Elite);

    public static Report Compute(ScoreSet data, Evaluation e)
    {
        var maps = new List<(MapInfo Map, double AtPredicted, double PassTech, double Elite)>();
        foreach (var map in data.Maps)
        {
            var lb = map.Leaderboard;
            if (!map.IsStandard || !(lb.PredictedAcc > 0.5 && lb.PredictedAcc < 1)) continue;
            // Against the expected acc: on the hardest maps the best plays have misses, which the rating allows for
            float expected = RatingMath.ExpectedAcc(lb);
            var at = RatingMath.PpOf(expected, "", lb);
            float eliteAcc = (float)(1 - ErrorRatio * (1 - expected));
            var elite = RatingMath.PpOf(eliteAcc, "", lb);
            if (!float.IsFinite(elite.Pp) || elite.Pp <= 0) continue;
            maps.Add((map, at.Pp, at.Pass + at.Tech, elite.Pp));
        }

        var bands = new List<(int Index, Band Band)>();
        for (int band = 0; band < StarRanges.Count; band++)
        {
            var inBand = maps.Where(m => m.Map.StarBand == band).ToList();
            if (inBand.Count == 0) continue;
            bands.Add((band, new Band(StarRanges.NameOf(band), inBand.Count, Median(inBand.Select(m => m.AtPredicted)),
                Median(inBand.Select(m => m.PassTech)), Median(inBand.Select(m => m.Elite)), Quantile(inBand.Select(m => m.Elite), 0.9), double.NaN)));
        }
        var referenceBands = bands.Where(b => b.Index >= ReferenceLow && b.Index < ReferenceHigh).ToList();
        double reference = referenceBands.Count > 0 ? referenceBands.Average(b => b.Band.Elite) : double.NaN;
        var result = bands.Select(b => b.Band with { Gap = b.Band.Elite / reference - 1 }).ToList();

        var order = Enumerable.Range(0, e.Pp.Length).Where(s => float.IsFinite(e.Pp[s])).OrderByDescending(s => e.Pp[s]).ToList();
        var plays = order.Take(TopPlays).Select(s => PlayOf(data, e, s)).ToList();
        int above = order.TakeWhile(s => e.Pp[s] > Target).Count();

        var topMaps = maps.OrderByDescending(m => m.Elite).Take(TopMaps).Select(m => new MapRow(m.Map.Leaderboard.Id, m.Map.Leaderboard.Name,
            m.Map.Leaderboard.DifficultyName, m.Map.Stars, m.Map.Leaderboard.PredictedAcc, m.Map.Leaderboard.NoteCount, m.AtPredicted, m.Elite)).ToList();

        return new Report(ErrorRatio, reference, result, plays, topMaps, above);
    }

    private static Play PlayOf(ScoreSet data, Evaluation e, int s)
    {
        var map = data.Maps[data.ScoreMap[s]];
        var lb = map.Leaderboard;
        string modifiers = data.ScoreModifiers[s];
        string? speed = modifiers.Split(',').FirstOrDefault(m => RatingMath.SpeedModifiers.Contains(m));
        float predicted = lb.PredictedAcc;
        if (speed != null && lb.ModifiersRating != null && RatingMath.SpeedRatings(lb.ModifiersRating, speed, lb.Curve) is { } ratings && ratings.PredictedAcc > 0)
            predicted = ratings.PredictedAcc;
        float acc = data.ScoreAcc[s];
        double ratio = predicted < 1 ? (1 - acc) / (1 - predicted) : double.NaN;
        return new Play(lb.Name, lb.DifficultyName, map.Stars, modifiers, acc, predicted, ratio, e.Pp[s], lb.NoteCount);
    }

    private static double Median(IEnumerable<double> values) => Quantile(values, 0.5);

    private static double Quantile(IEnumerable<double> values, double q)
    {
        var sorted = values.OrderBy(v => v).ToList();
        if (sorted.Count == 0) return double.NaN;
        double position = q * (sorted.Count - 1);
        int low = (int)Math.Floor(position);
        int high = Math.Min(low + 1, sorted.Count - 1);
        return sorted[low] + (sorted[high] - sorted[low]) * (position - low);
    }
}
