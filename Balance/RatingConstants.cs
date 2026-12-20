using RatingAPI.Pp;
using RatingAPI.Ratings;

namespace portaBLe.Balance;

// Rating constants the balance tuner can change without analysing any map again: each is a simple transform of the stored
// ratings (RatingsTransform)
public class RatingConstants
{
    // The Analyzer's PassRating.Scale: pass ratings are proportional to it
    public double PassCalibration { get; set; } = 0.6917;
    // The Analyzer's PassRating.OneHandNerf: pass *= 1 - (1 - handsRatio) * nerf. handsRatio isn't stored, so only OneSaber maps (0) are
    // transformed, although one-handed Standard maps are affected too in reality.
    public double OneSaberNerf { get; set; } = 0.343;
    // PpFormula.TechWeight: scales tech pp without changing the tech ratings. Follows the default formula, since the tuner
    // re-scores with the formula in code.
    public double TechWeight { get; set; } = new PpFormula().TechWeight;
    // acc rating = AccScale / curve(effective acc + AccOffset) (AccRating)
    public double AccScale { get; set; } = AccRating.Scale;
    public double AccOffset { get; set; } = AccRating.Offset;
    // AccRating.HighEbpmSlope: acc taken off the effective acc per 100 peak ebpm above its knee
    public double EbpmSlope { get; set; } = AccRating.HighEbpmSlope;

    public RatingConstants Clone() => (RatingConstants)MemberwiseClone();

    public override string ToString() => FormattableString.Invariant(
        $"pass calibration {PassCalibration:0.####}, OneSaber nerf {OneSaberNerf:0.###}, tech weight {TechWeight:0.####}, acc scale {AccScale:0.####}, acc offset {AccOffset:0.####}, ebpm slope {EbpmSlope:0.#####}");
}
