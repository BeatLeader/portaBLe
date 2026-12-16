using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Numerics;

namespace portaBLe.DB;

// A ranked difficulty. Everything below "Ratings" is computed by portaBLe: 0 (or null) means "not filled yet" in databases
// built before the column existed, except where said otherwise.
public class Leaderboard
{
    [StringLength(25, MinimumLength = 0)]
    public string Id { get; set; }
    [StringLength(150, MinimumLength = 0)]
    public string Name { get; set; }
    public string Hash { get; set; }
    [StringLength(25, MinimumLength = 0)]
    public string SongId { get; set; }
    [StringLength(25, MinimumLength = 0)]
    public string ModeName { get; set; }
    [StringLength(25, MinimumLength = 0)]
    public string DifficultyName { get; set; }
    [StringLength(150, MinimumLength = 0)]
    public string Cover { get; set; }
    [StringLength(200, MinimumLength = 0)]
    public string Mapper { get; set; }
    public ICollection<Score> Scores { get; set; }

    // ---- Ratings (RatingsRefresh.Rerate), without a speed modifier. ModifiersRating has those of SS / FS / SF -------------

    // What a 96% score is worth, on the star scale (PpCalculator.ToStars)
    public float Stars { get; set; }
    public float PassRating { get; set; }
    // Includes the acc reweighter's multiplier (AccReweight)
    public float AccRating { get; set; }
    public float TechRating { get; set; }
    // The Acc AI's prediction (0.95 = 95%)
    public float PredictedAcc { get; set; }
    // The acc reweighter's multiplier of the acc rating (AccReweighter; 0 or 1 = none): the only rating change that
    // comes from scores
    public float AccReweight { get; set; }
    // The map's acc curve (RatingAPI's Curve.GetCurve). Empty: the base curve.
    public List<Vector2> Curve { get; set; } = new();
    public ModifiersRating? ModifiersRating { get; set; }

    // Inputs of the acc rating (RatingAPI's AccRating), stored so it can be rebuilt without analyzing the map again: the
    // Analyzer's mean hit distance (m) and hard swing ratio
    public float HitDistance { get; set; }
    public float HardSwingRatio { get; set; }

    // ---- Map statistics (RatingsRefresh.Rerate, or StoreMapStatistics without rating the maps again) ------------------------

    // Seconds
    public float Duration { get; set; }
    // Base note jump speed, from Info.dat
    public float Njs { get; set; }
    // Color notes (no bombs, chains or arcs), and the seconds from the first to the last: the acc curve's low note nerf
    public int NoteCount { get; set; }
    public float NoteSpan { get; set; }
    public float MultiPercentage { get; set; }
    public float LinearPercent { get; set; }
    public float ParityErrors { get; set; }
    public float BombAvoidances { get; set; }
    public int DodgeWalls { get; set; }
    public int CrouchWalls { get; set; }
    public int Inlines { get; set; }
    // The fastest 4 swings in a row of a hand, on average, in effective BPM
    public float PeakEbpm { get; set; }

    // ---- Tags (TagsRefresh) -------------------------------------------------------------------------------------------------

    public bool IsLinear { get; set; }
    public bool IsFitbeat { get; set; }
    public bool IsBombReset { get; set; }
    public bool IsInline { get; set; }
    // "acc", "tech", "midspeed", "speed" or "extreme", from the tagging model on the ratings. Null = not set.
    public string? MapType { get; set; }
    // The same as tagged by hand on BeatLeader (ManualTagsImport), to check MapType against. Null = not tagged by hand.
    public string? ManualMapType { get; set; }

    // ---- Scores (LeaderboardsRefresh) ---------------------------------------------------------------------------------------

    public int Count { get; set; }
    // Scores whose weight in their player's profile is over 0.8 / 0.95
    public int Count80 { get; set; }
    public int Count95 { get; set; }
    // Scores far above their player's other plays (OutliersRefresh)
    public int OutlierCount { get; set; }
    // Average weight, and the average of the top third
    public float Average { get; set; }
    public float Percentile { get; set; }
    // Scores of top 250 players within their top 40 plays
    public float Top250 { get; set; }
    public float TotalPP { get; set; }
    // Average pp / the player's top pp, over players with 50+ ranked plays and over all of them
    public float PPRatioFiltered { get; set; }
    public float PPRatioUnfiltered { get; set; }
    // Average pp / top pp x weight over the top third of the scores by weight, of players with more than that many plays
    // (Megametric: 75)
    public float Megametric { get; set; }
    public float Megametric125 { get; set; }
    public float Megametric75 { get; set; }
    public float Megametric40 { get; set; }

    // ---- Worth: how much the map pays its players compared with other maps of its stars (+0.04 = 4% more). Null with too few
    // scores. Nomod scores only: SS / FS / SF have their own in ModifiersRating ---------------------------------------------------

    // The worth measure (WorthMeasure): the same players against their other maps at their level. Used by the balance
    // tuner and the acc reweighter.
    public float? Worth { get; set; }
    // The same fitted to the mean, median, 75th and 90th percentile of the residuals (WorthMeasure.Quantile; Worth is one of
    // them), and the highest minus the lowest. For comparison only.
    public float? WorthMean { get; set; }
    public float? WorthMedian { get; set; }
    public float? WorthP75 { get; set; }
    public float? WorthP90 { get; set; }
    public float? WorthSpread { get; set; }
    // Megametric75 over what maps of its stars average, - 1. Kept for comparison: it weights scores by their position in the
    // player's profile, so it overreacts to rating changes and inflates maps played by players with few high plays.
    public float? MegametricWorth { get; set; }
    // By player rank: pp / top pp of the players ranked in that range (#1-20, #21-100, #101-1000,
    // #1001-3000, #3001-10000), against the maps of its stars
    public float? WorthRank20 { get; set; }
    public float? WorthRank100 { get; set; }
    public float? WorthRank1000 { get; set; }
    public float? WorthRank3000 { get; set; }
    public float? WorthRank10000 { get; set; }

    // ---- Top plays (TopPlaySharesRefresh) -----------------------------------------------------------------------------------

    // The share of the map's players whose best play it is by a margin, and that over the median share of the maps of its stars.
    // What the acc reweighter's top play share limiter measures (ReweightSettings.TopPlayShare...).
    public float? TopPlayShare { get; set; }
    public float? TopPlayShareRelative { get; set; }

    // ---- Balance metrics (BalanceMetricsRefresh): nomod scores of players with BalanceMetricsRefresh.MinPlays+ ranked plays.
    // Null with fewer than MinPlayers of them on the map. "Near" maps: within StarWindow stars ------------------------------------

    // The share of them for whom it's in their top 20 / 50 plays. Depends on who plays the map as much as on its pay: read it
    // with PlayersRankRelative.
    public float? Top20Share { get; set; }
    public float? Top50Share { get; set; }
    // Mean pp of its 5 best plays over the median of the near maps with a similar play count, - 1
    public float? Top5Relative { get; set; }
    // Median rank of its players over that of the near maps (0.8 = stronger players than usual for its stars)
    public float? PlayersRankRelative { get; set; }
    // Each player's acc - predicted acc, minus their own median on the near maps; the median over its players
    public float? AccVsPredicted { get; set; }
    // Its best nomod play (pp), and the play the world's best would typically get: at the predicted acc plus how far above it
    // they land on maps of its stars. For maps nobody strong has played yet.
    public float? TopPlayPp { get; set; }
    public float? EmulatedTopAcc { get; set; }
    public float? EmulatedTopPp { get; set; }
    // The same at the acc of the best specialist of its kind of map (MapKinds)
    public float? SpecialistTopAcc { get; set; }
    public float? SpecialistTopPp { get; set; }

    // ---- Empirical stars (EmpiricalStarsRefresh) ----------------------------------------------------------------------------

    // A yardstick from scores alone: how hard the map is to acc, and the median stars of the maps that are as hard.
    // Stars - EmpiricalStars > 0: rated harder than players find it to acc (pass difficulty isn't in it).
    public float? EmpiricalDifficulty { get; set; }
    public float? EmpiricalStars { get; set; }

    [NotMapped]
    public float Count80Ratio => Count > 0 ? Count80 / (float)Count : 0;
    [NotMapped]
    public float Count95Ratio => Count > 0 ? Count95 / (float)Count : 0;
    [NotMapped]
    public float Count95to80Ratio => Count80 > 0 ? Count95 / (float)Count80 : 0;

    // Curves are stored as text, "x,y;x,y;..." (CurveModelConfig)
    public static List<Vector2> ParseCurve(string? data)
    {
        var result = new List<Vector2>();
        if (string.IsNullOrWhiteSpace(data)) return result;

        foreach (var point in data.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = point.Split(',');
            if (parts.Length == 2
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            {
                result.Add(new Vector2(x, y));
            }
        }
        return result;
    }

    public static string SerializeCurve(IEnumerable<Vector2>? curve)
    {
        if (curve == null) return string.Empty;
        return string.Join(';', curve.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:R},{p.Y:R}")));
    }
}
