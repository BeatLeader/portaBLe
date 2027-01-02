namespace portaBLe.Balance;

// What the balance tools save as JSON in wwwroot and the Balance Tuning page reads (the property names are the JSON's)

public class BalanceTuningResult
{
    public DateTime GeneratedAt { get; set; }
    // WorthMeasure.Label (empty in old files: Megametric75)
    public string WorthMeasure { get; set; } = "";
    public int OneSaberMaps { get; set; }
    public RatingConstants RatedWith { get; set; } = new();
    public RatingConstants SuggestedConstants { get; set; } = new();
    public BalancePoint Current { get; set; } = new();
    public BalancePoint Suggested { get; set; } = new();
    public List<KnobSweep> Sweeps { get; set; } = new();
}

public class BalancePoint
{
    public RatingConstants Constants { get; set; } = new();
    public BalanceStats Balance { get; set; } = new();
    public BalanceSummary Summary { get; set; } = new();
    public List<BandPoint> Bands { get; set; } = new();
    public AccShortfall Shortfall { get; set; } = new();
}

// Each map's top 10 nomod accuracies against the effective acc its acc rating uses, in points (BalanceMetrics.Shortfall)
public class AccShortfall
{
    public int Maps { get; set; }
    // Median over all maps: what the acc offset absorbs
    public double Median { get; set; }
    public List<ShortfallGroup> ByStars { get; set; } = new();
    public List<ShortfallGroup> ByPeakEbpm { get; set; } = new();
    public List<ShortfallGroup> ByPass { get; set; } = new();
    public List<ShortfallGroup> ByPredictedAcc { get; set; } = new();
    // Groups whose median is off the overall one by more than the tolerance
    public List<string> Inconsistencies { get; set; } = new();
}

public class ShortfallGroup
{
    public string Name { get; set; } = "";
    public int Maps { get; set; }
    public double Median { get; set; }
    public double Mean { get; set; }
    // Median minus the overall median
    public double Offset { get; set; }
}

public class BalanceSummary
{
    public double Top1Pp { get; set; }
    public double Top10Pp { get; set; }
    public double Top100Pp { get; set; }
    public double Top1000Pp { get; set; }
    // Spearman correlation with the ranking from the constants in code, today's top 1000
    public double RankCorrelationTop1000 { get; set; }
    public double AverageRankChangeTop100 { get; set; }
    // Star ranges where the top 100 players' median pp / the median pp at the predicted acc drops compared with the
    // range below (should be 0)
    public int ProgressionInversions { get; set; }
    public int PpAtPredictedInversions { get; set; }
    // Progression: pp gained per star (slope over star ranges) at the predicted acc, and for the top 100 players' scores
    public double PpPerStarAtPredicted { get; set; }
    public double PpPerStarTopPlayers { get; set; }
    // Maps under 10 stars whose best score is worth 700pp+, and how different the share of 700pp+ maps is between star
    // ranges with 30+ maps (coefficient of variation, lower = more similar)
    public int MapsUnder9Stars700 { get; set; }
    public double Share700Spread { get; set; }
}

public class PpFormulaResult
{
    public DateTime GeneratedAt { get; set; }
    public string Formula { get; set; } = "";
    public RatingConstants RatedWith { get; set; } = new();
    public BalancePoint Current { get; set; } = new();
    public List<FormulaSweep> Sweeps { get; set; } = new();
}

public class FormulaSweep
{
    public string Knob { get; set; } = "";
    public string Explanation { get; set; } = "";
    public double CurrentValue { get; set; }
    public List<FormulaPoint> Points { get; set; } = new();
}

public class FormulaPoint
{
    public double Value { get; set; }
    public BalancePoint Point { get; set; } = new();
}

public class BandPoint
{
    public string Band { get; set; } = "";
    public int Maps { get; set; }
    public double MegametricMean { get; set; }
    public double PpAtPredicted { get; set; }
    public double TopPlayersMedianPp { get; set; }
    public int TopPlayersScores { get; set; }
    // Best pp set on each map: median, and how many / what share of the range's played maps reach 700pp
    public double BestPpMedian { get; set; }
    public int Maps700 { get; set; }
    public double Share700 { get; set; }
}

public class BalanceStats
{
    public int Maps { get; set; }
    // Change of a map's worth (WorthMeasure) per +10% of pass / acc / tech pp share at the predicted acc,
    // and per +1 point of predicted acc. 0 = balanced.
    public double PassShareSlope { get; set; }
    public double AccShareSlope { get; set; }
    public double TechShareSlope { get; set; }
    // The tech slope with worth fit on each rank band's players alone, and their average (the tuner's TechWeight target
    // when BalanceTuner.TechByRank): the overall worth is a P75 that players ranked lower dominate, so a tech fix for the
    // top players' shortfall can look like an overpay there
    public List<RankTechSlope> TechShareSlopeByRank { get; set; } = new();
    public double TechShareSlopeRanked { get; set; }
    public double PredictedAccSlope { get; set; }
    // Worth of the top 20% of maps minus the bottom 20%, by predicted acc / pass share / tech share (0 = balanced)
    public double PredictedAccGap { get; set; }
    public double PassShareGap { get; set; }
    public double TechShareGap { get; set; }
    // OneSaber maps' average worth minus Standard maps' of the same stars (0 = balanced)
    public int OneSaberMaps { get; set; }
    public double OneSaberGap { get; set; }
    // Maps of HighEbpm peak ebpm and more against other maps of the same stars
    public int HighEbpmMaps { get; set; }
    public double HighEbpmGap { get; set; }
    // Typical distance of a map's worth from what maps of its stars average (lower = more even)
    public double WorthSpread { get; set; }
    // Where the top 1000 players' weighted pp comes from
    public double Top1000PassShare { get; set; }
    public double Top1000AccShare { get; set; }
    public double Top1000TechShare { get; set; }
    public List<MapTypeWorth> ByType { get; set; } = new();
}

public class RankTechSlope
{
    public string Ranks { get; set; } = "";
    public int Maps { get; set; }
    public double Slope { get; set; }
}

public class MapTypeWorth
{
    public string Type { get; set; } = "";
    public int Maps { get; set; }
    // Average worth relative to the star range (+0.10 = 10% more valuable than the average map of the same stars)
    public double Worth { get; set; }
}

public class KnobSweep
{
    public string Knob { get; set; } = "";
    public string Target { get; set; } = "";
    public int Round { get; set; }
    public double Suggested { get; set; }
    public bool AtEdge { get; set; }
    // Why the constant was left where it was, null when it was moved
    public string? Kept { get; set; }
    public List<SweepPoint> Points { get; set; } = new();
}

public class SweepPoint
{
    public double Value { get; set; }
    public double Target { get; set; }
    public double RankCorrelationTop1000 { get; set; }
    public int StarOrderBreaks { get; set; }
    public double Top100Pp { get; set; }
}
