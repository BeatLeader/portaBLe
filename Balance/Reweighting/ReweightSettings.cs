namespace portaBLe.Balance.Reweighting;

// The acc reweighter's settings, explained in docs/acc-reweighter.md. Changes are natural logs of the multipliers, so a buff and a
// nerf of the same size mirror each other.
public static class ReweightSettings
{
    // Fit
    public static int Passes { get; set; } = 3;
    public static double[] Strengths { get; set; } = { 0.1, 0.2, 0.35, 0.5, 0.7, 1.0, 1.3, 1.6, 2.0 };   // fractions of the step each pass tries
    public static int CandidateParallelism { get; set; } = 4;   // strengths measured at once (about 150 MB each)
    public static double Applied { get; set; } = 0.7;   // fraction of each map's gap that is closed
    public static int HeldOutSplits { get; set; } = 3;   // splits of the players that decide how far to fit
    public static double CenterBandwidth { get; set; } = 0.5;   // stars around a map whose median multiplier is kept at x1

    // Maps that keep x1: too few notes, or a worth from too few scores
    public static int MinNotes { get; set; } = 115;
    public static int MinWorthScores { get; set; } = 40;

    // Gaps within the noise are ignored. NoisePerScore comes from the `worthnoise` command.
    public static double NoiseDeadZone { get; set; } = 2;
    public static double NoisePerScore { get; set; } = 0.10;

    // Largest change of an acc rating, before Applied. Wider for gaps past LargeGapFrom, fully from LargeGapFull.
    public static double MaxChange { get; set; } = 0.1322;
    public static double LargeGapMaxChange { get; set; } = 0.1911;
    public static double LargeGapFrom { get; set; } = 0.033;
    public static double LargeGapFull { get; set; } = 0.066;

    // Low star maps are nerfed less: they keep this much of their gap, within their own largest change
    public static double LowStarTolerance { get; set; } = 0.13;
    public static double LowStarMaxChange { get; set; } = 0.1203;
    public static double LowStarStart { get; set; } = 4.5972;
    public static double LowStarEnd { get; set; } = 5.5587;

    // How much worth responds to a multiplier
    public static double MinAccShare { get; set; } = 0.3;
    public static double ResponseNoise { get; set; } = 0.016;   // a map moved by this much counts half
    public static double ResponseRange { get; set; } = 3;   // most a map's response may differ from the others'
    public static double StarResponseProbe { get; set; } = 0.03;
    public static double StarResponseBandwidth { get; set; } = 0.8999;   // stars

    // How much worse the balance between kinds of maps may get (slopes, gaps)
    public static double GuardTolerance { get; set; } = 0.004;
    public static double GapTolerance { get; set; } = 0.0075;
    public static double GuardMarginWarning { get; set; } = 0.25;   // warns within this fraction of a tolerance

    public static double SlopeCorrectionTolerance { get; set; } = 0.0005;
    public static double SlopeCorrectionStep { get; set; } = 0.005;
    public static double SlopeCorrectionMax { get; set; } = 0.1;
    public static int SlopeCorrectionSteps { get; set; } = 5;

    // How far from average (0) a change may take a map's worth
    public static double WorthLimit { get; set; } = 0.025;
    public static int WorthLimitRounds { get; set; } = 8;

    // The most a buff may put a map's best scores above their players' best other play
    public static double TopPlayMarginPp { get; set; } = 10;
    public static int TopPlayPlayers { get; set; } = 1;   // players past the margin that trigger a cut
    public static int TopPlayMinScores { get; set; } = 30;   // scores of a player who counts
    public static int TopPlayTopScores { get; set; } = 10;   // best scores of the map that count
    public static int TopPlayRounds { get; set; } = 6;

    // Cuts maps that are the best play of far more players than the maps of their stars
    public static double TopPlayShareRatio { get; set; } = 3;
    public static int TopPlayShareMinScores { get; set; } = 75;   // scores of a player who counts
    public static int TopPlayShareMinTops { get; set; } = 10;
    public static int TopPlayShareMinPlayers { get; set; } = 30;
    public static double TopPlayShareBandwidth { get; set; } = 0.8999;   // stars
    public static double TopPlayShareFloor { get; set; } = 0.005;
    public static double TopPlayShareProbe { get; set; } = 0.03;

    public static Dictionary<string, object?> All() => typeof(ReweightSettings).GetProperties().ToDictionary(p => p.Name, p => p.GetValue(null));
}
