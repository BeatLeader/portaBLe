using portaBLe.DB;
using RatingAPI.Curves;
using RatingAPI.Pp;
using System.Numerics;

namespace portaBLe.Refresh;

// The pp of scores and the stars of maps with portaBLe's models. The formulas are RatingAPI's (Pp, Ratings and Curves), as on
// the server: nothing is computed here.
public static class RatingMath
{
    // The modifiers with their own ratings, as they're written in scores
    public static readonly string[] SpeedModifiers = { "SS", "FS", "SF" };

    public static bool IsOneSaber(string? modeName) => string.Equals(modeName, "OneSaber", StringComparison.OrdinalIgnoreCase);

    // Scores paid by the map's own ratings: no speed modifier and no NF (worth nothing)
    public static bool IsNomod(string? modifiers) =>
        string.IsNullOrEmpty(modifiers) || !modifiers.ToUpperInvariant().Split(',').Any(m => m is "SS" or "FS" or "SF" or "NF");

    // A score's pp on a leaderboard, with its speed modifier's ratings when it has one. curve: instead of the leaderboard's
    public static ScorePp PpOf(float accuracy, string modifiers, Leaderboard lb, IReadOnlyList<Vector2>? curve = null)
    {
        curve ??= lb.Curve;
        return PpCalculator.PpOf(accuracy, modifiers, NomodRatings(lb, curve), SpeedRatingsOf(modifiers, lb, curve));
    }

    // A nomod score's pp at the predicted acc on the base curve: what the map's pp is made of
    public static ScorePp PpAtPredicted(Leaderboard lb) =>
        PpCalculator.PpOf(lb.PredictedAcc, "", new MapRatings(lb.AccRating, lb.PassRating, lb.TechRating, null, lb.PredictedAcc));

    public static MapRatings NomodRatings(Leaderboard lb, IReadOnlyList<Vector2>? curve = null) =>
        new(lb.AccRating, lb.PassRating, lb.TechRating, curve ?? lb.Curve, lb.PredictedAcc);

    // A speed modifier's ratings and curve (the leaderboard's when it has none). Null: not a speed modifier.
    public static MapRatings? SpeedRatings(ModifiersRating mod, string modifier, IReadOnlyList<Vector2>? nomodCurve)
    {
        var own = mod.GetCurve(modifier);
        var curve = own != null && own.Count >= 2 ? own : nomodCurve;
        return modifier switch
        {
            "SS" => new MapRatings(mod.SSAccRating, mod.SSPassRating, mod.SSTechRating, curve, mod.SSPredictedAcc),
            "FS" => new MapRatings(mod.FSAccRating, mod.FSPassRating, mod.FSTechRating, curve, mod.FSPredictedAcc),
            "SF" => new MapRatings(mod.SFAccRating, mod.SFPassRating, mod.SFTechRating, curve, mod.SFPredictedAcc),
            _ => null,
        };
    }

    // Sets a speed modifier's ratings and curve (not its stars: SetStars)
    public static void SetSpeedRatings(ModifiersRating mod, string modifier, MapRatings ratings)
    {
        var curve = ratings.Curve?.ToList() ?? new List<Vector2>();
        switch (modifier)
        {
            case "SS":
                (mod.SSAccRating, mod.SSPassRating, mod.SSTechRating, mod.SSPredictedAcc) = (ratings.AccRating, ratings.PassRating, ratings.TechRating, ratings.PredictedAcc);
                mod.SSCurve = curve;
                break;
            case "FS":
                (mod.FSAccRating, mod.FSPassRating, mod.FSTechRating, mod.FSPredictedAcc) = (ratings.AccRating, ratings.PassRating, ratings.TechRating, ratings.PredictedAcc);
                mod.FSCurve = curve;
                break;
            case "SF":
                (mod.SFAccRating, mod.SFPassRating, mod.SFTechRating, mod.SFPredictedAcc) = (ratings.AccRating, ratings.PassRating, ratings.TechRating, ratings.PredictedAcc);
                mod.SFCurve = curve;
                break;
            default:
                throw new ArgumentException($"{modifier} isn't a speed modifier with its own ratings");
        }
    }

    // The ratings of a score's first speed modifier. Null: none.
    private static MapRatings? SpeedRatingsOf(string modifiers, Leaderboard lb, IReadOnlyList<Vector2>? curve)
    {
        if (lb.ModifiersRating == null || string.IsNullOrEmpty(modifiers)) return null;
        foreach (var modifier in modifiers.ToUpper().Split(","))
        {
            if (SpeedRatings(lb.ModifiersRating, modifier, curve) is MapRatings ratings) return ratings;
        }
        return null;
    }

    public static float StarsOf(Leaderboard lb) => PpCalculator.ToStars(NomodRatings(lb));

    // Sets the stars of a leaderboard and of its speed modifiers from their ratings and curves
    public static void SetStars(Leaderboard lb)
    {
        lb.Stars = StarsOf(lb);
        var mod = lb.ModifiersRating;
        if (mod == null) return;
        mod.SSStars = PpCalculator.ToStars(SpeedRatings(mod, "SS", lb.Curve)!.Value);
        mod.FSStars = PpCalculator.ToStars(SpeedRatings(mod, "FS", lb.Curve)!.Value);
        mod.SFStars = PpCalculator.ToStars(SpeedRatings(mod, "SF", lb.Curve)!.Value);
    }

    // The acc the acc rating reads: the predicted acc (a full combo's) less the miss cost on the hardest maps (AccRating.MissCostOf).
    // The balance checks measure players against this.
    public static float ExpectedAcc(Leaderboard lb) =>
        lb.PredictedAcc > 0 ? (float)(lb.PredictedAcc - RatingAPI.Ratings.AccRating.MissCostAt(lb.PredictedAcc, lb.PassRating, lb.TechRating)) : lb.PredictedAcc;

    // The acc reweighter's multiplier of a leaderboard's acc ratings (1 = none)
    public static double AccReweightOf(Leaderboard lb) => lb.AccReweight > 0 ? lb.AccReweight : 1;

    // A map's stored curve
    public static List<Vector2> CurveOf(double predictedAcc, double sliderShare, int noteCount) =>
        AccCurve.ToVectors(AccCurve.Build(new CurveInputs(predictedAcc, sliderShare, noteCount)));
}
