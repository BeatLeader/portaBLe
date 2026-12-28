using portaBLe.DB;
using portaBLe.Refresh;
using RatingAPI.Pp;
using RatingAPI.Ratings;
using Analyzed = beatleader_analyzer.BeatmapScanner.Data.Ratings;

namespace portaBLe.Balance;

// Ratings as other constants would give them, from the stored ones
public static class RatingsTransform
{
    // The maps with their ratings (and speed modifier ratings) moved from one set of constants to another, and their stars
    public static ScoreSet Apply(ScoreSet source, RatingConstants from, RatingConstants to)
    {
        var maps = new MapInfo[source.Maps.Length];
        Parallel.For(0, maps.Length, i =>
        {
            var original = source.Maps[i];
            var lb = original.Leaderboard;
            // The high ebpm and high tech corrections are for nomod only
            (float Pass, float Tech, float Acc) Moved(float pass, float tech, float acc, float predictedAcc, bool nomod = false) =>
                Transform(pass, tech, acc, predictedAcc, lb.HitDistance, lb.HardSwingRatio, nomod ? lb.PeakEbpm : 0, nomod, original.IsOneSaber, from, to);

            var (pass, tech, acc) = Moved(lb.PassRating, lb.TechRating, lb.AccRating, lb.PredictedAcc, true);
            var copy = Copy(lb, pass, tech, acc);
            if (lb.ModifiersRating is ModifiersRating mod)
            {
                copy.ModifiersRating = Copy(mod,
                    Moved(mod.SSPassRating, mod.SSTechRating, mod.SSAccRating, mod.SSPredictedAcc),
                    Moved(mod.FSPassRating, mod.FSTechRating, mod.FSAccRating, mod.FSPredictedAcc),
                    Moved(mod.SFPassRating, mod.SFTechRating, mod.SFAccRating, mod.SFPredictedAcc));
            }
            float stars = RatingMath.StarsOf(copy);
            maps[i] = new MapInfo { Leaderboard = copy, Stars = stars, StarBand = StarRanges.Of(stars), Scores = original.Scores };
        });
        return source.WithMaps(maps);
    }

    private static (float Pass, float Tech, float Acc) Transform(float pass, float tech, float accRating, float predictedAcc, float hitDistance, float hardSwingRatio, double peakEbpm, bool nomod, bool oneSaber,
        RatingConstants from, RatingConstants to)
    {
        double newPass = pass * (to.PassCalibration / from.PassCalibration);
        if (oneSaber)
        {
            newPass *= (1 - to.OneSaberNerf) / Math.Max(1e-6, 1 - from.OneSaberNerf);
        }

        // The pass factor of the Analyzer's tech rating follows the new pass (speed weighted tech has none)
        double newTech = tech;
        double oldFactor = Analyzed.TechPassFactor(pass);
        double newFactor = Analyzed.TechPassFactor(newPass);
        if (!Analyzer.BeatmapScanner.Algorithm.TechRating.SpeedWeighted && oldFactor > 1e-6)
        {
            newTech = tech * (newFactor / oldFactor);
        }

        double newAcc = accRating;
        if (predictedAcc > 0)
        {
            // AccRating.Rate with its corrections, the high pass one at the new pass, the high ebpm one with each slope
            double oldEffective = AccRating.EffectiveAcc(predictedAcc, pass, hitDistance, peakEbpm, from.EbpmSlope, nomod ? tech : 0);
            double newEffective = AccRating.EffectiveAcc(predictedAcc, newPass, hitDistance, peakEbpm, to.EbpmSlope, nomod ? newTech : 0);
            double oldBase = from.AccScale / AccRating.CurveValue(predictedAcc, oldEffective + from.AccOffset)
                * AccRating.HardSwingMultiplier(pass, hardSwingRatio);
            double newBase = to.AccScale / AccRating.CurveValue(predictedAcc, newEffective + to.AccOffset)
                * AccRating.HardSwingMultiplier(newPass, hardSwingRatio);
            if (oldBase > 0 && double.IsFinite(newBase)) newAcc = accRating * newBase / oldBase;
        }
        return ((float)newPass, (float)newTech, (float)newAcc);
    }

    // A leaderboard with other ratings: what the balance tools read of it. Without its speed modifier ratings.
    public static Leaderboard Copy(Leaderboard lb, float pass, float tech, float acc) => new()
    {
        Id = lb.Id,
        Name = lb.Name,
        Hash = lb.Hash,
        ModeName = lb.ModeName,
        DifficultyName = lb.DifficultyName,
        PredictedAcc = lb.PredictedAcc,
        Curve = lb.Curve,
        HitDistance = lb.HitDistance,
        HardSwingRatio = lb.HardSwingRatio,
        PeakEbpm = lb.PeakEbpm,
        PassRating = pass,
        TechRating = tech,
        AccRating = acc,
    };

    public static ModifiersRating Copy(ModifiersRating mod, (float Pass, float Tech, float Acc) ss, (float Pass, float Tech, float Acc) fs, (float Pass, float Tech, float Acc) sf) => new()
    {
        Id = mod.Id,
        SSPredictedAcc = mod.SSPredictedAcc, SSPassRating = ss.Pass, SSTechRating = ss.Tech, SSAccRating = ss.Acc, SSCurve = mod.SSCurve,
        FSPredictedAcc = mod.FSPredictedAcc, FSPassRating = fs.Pass, FSTechRating = fs.Tech, FSAccRating = fs.Acc, FSCurve = mod.FSCurve,
        SFPredictedAcc = mod.SFPredictedAcc, SFPassRating = sf.Pass, SFTechRating = sf.Tech, SFAccRating = sf.Acc, SFCurve = mod.SFCurve,
    };

    // Everything measured with the constants in to, from ratings made with those in from. reference: today's ranking
    public static BalancePoint Measure(ScoreSet source, RatingConstants from, RatingConstants to, Evaluation reference) => WithTechWeight(to, () =>
    {
        var data = Apply(source, from, to);
        var e = Evaluation.Of(data);
        var worth = WorthMeasure.OfMaps(data, e, out var bandMeans);
        var balance = BalanceMetrics.Measure(data, e, worth);
        if (BalanceTuner.TechByRank)
        {
            balance.TechShareSlopeByRank = BalanceMetrics.TechSlopeByRank(data, e);
            balance.TechShareSlopeRanked = balance.TechShareSlopeByRank.Count > 0
                ? balance.TechShareSlopeByRank.Average(r => r.Slope) : balance.TechShareSlope;
        }
        return new BalancePoint
        {
            Constants = to.Clone(),
            Balance = balance,
            Summary = BalanceMetrics.Summarize(data, e, reference),
            Bands = BalanceMetrics.Bands(data, e, reference, bandMeans),
            Shortfall = BalanceMetrics.Shortfall(data, to),
        };
    });

    // Today's pp and ranking
    public static Evaluation Reference(ScoreSet source, RatingConstants ratedWith) =>
        WithTechWeight(ratedWith, () => Evaluation.Of(Apply(source, ratedWith, ratedWith)));

    // Runs with PpFormula.Current's TechWeight set to the candidate's (the rest of the formula as it is)
    private static T WithTechWeight<T>(RatingConstants constants, Func<T> run)
    {
        var original = PpFormula.Current;
        if (Math.Abs(original.TechWeight - constants.TechWeight) < 1e-12) return run();
        var formula = original.Clone();
        formula.TechWeight = constants.TechWeight;
        PpFormula.Current = formula;
        try
        {
            return run();
        }
        finally
        {
            PpFormula.Current = original;
        }
    }
}
