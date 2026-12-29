using Microsoft.AspNetCore.Mvc;
using portaBLe.Balance;
using portaBLe.DB;
using portaBLe.Refresh;
using portaBLe.Services;

namespace portaBLe.Pages;

// The balance goals' checks (Balance.BalanceGoals) of two databases, from what the goals command stored in them
public class BalanceGoalsModel : BasePageModel
{
    public List<DatabaseConfig> AllDatabases { get; set; } = new();
    public string Database1 { get; set; } = "";
    public string Database2 { get; set; } = "";
    public string Name1 { get; set; } = "";
    public string Name2 { get; set; } = "";
    public BalanceGoals.Report? Report1 { get; set; }
    public BalanceGoals.Report? Report2 { get; set; }

    public BalanceGoalsModel(DatabaseService dbService) : base(dbService) { }

    public async Task<IActionResult> OnGetAsync(string? db1 = null, string? db2 = null)
    {
        AllDatabases = _dbService.GetAvailableDatabases();
        Database1 = _dbService.Listed(db1) ?? AllDatabases.ElementAtOrDefault(0)?.FileName ?? "";
        Database2 = _dbService.Listed(db2) ?? AllDatabases.ElementAtOrDefault(1)?.FileName ?? Database1;
        Name1 = AllDatabases.FirstOrDefault(d => d.FileName == Database1)?.Name ?? Database1;
        Name2 = AllDatabases.FirstOrDefault(d => d.FileName == Database2)?.Name ?? Database2;
        Report1 = await Load(Database1);
        Report2 = await Load(Database2);
        return Page();
    }

    // Database 2 is shown next to Database 1
    public bool Compare => Report2 != null && Database1 != Database2;

    private async Task<BalanceGoals.Report?> Load(string database)
    {
        if (string.IsNullOrEmpty(database)) return null;
        using var context = GetDbContext(database);
        return await BalanceGoalsRefresh.Load(context);
    }

    // ---- Verdicts: what each goal's numbers mean, as Good / Watch / Off -------------------------------------------------------

    public enum Status { Good, Watch, Off, Missing }

    public record Verdict(Status Status, string Result);

    // Within good of 0: Good, within watch: Watch, else Off
    public static Status Near(double value, double good, double watch) =>
        !double.IsFinite(value) ? Status.Missing : Math.Abs(value) <= good ? Status.Good : Math.Abs(value) <= watch ? Status.Watch : Status.Off;

    // At least good: Good, at least watch: Watch, else Off
    public static Status AtLeast(double value, double good, double watch) =>
        !double.IsFinite(value) ? Status.Missing : value >= good ? Status.Good : value >= watch ? Status.Watch : Status.Off;

    // Goal 1: % of maps in no top 20 of players near their level
    public const double UnusedGood = 1, UnusedWatch = 3;
    // Goal 2: median correlation of stars and pp
    public const double ProgressionGood = 0.5, ProgressionWatch = 0.3;
    // Goal 3: % from the reference, by star range (40 maps) and by kind
    public const double StarGood = 3, StarWatch = 6, KindGood = 2, KindWatch = 4;
    // Goal 4: % from all 6+ star maps at the same accuracy
    public const double LevelGood = 2, LevelWatch = 4;
    // Goal 5: groups of maps flagged
    public const int CurveWatch = 2;
    // Goal 6: % from the 6-13 star reference, by star range from 6 stars (10+ maps). Under 6 stars: below the reference by at
    // least StepGood % (stepping stones)
    public const double EliteGood = 3, EliteWatch = 6, EliteMinMaps = 10, StepGood = 3;
    // Goal 7: speed modifier cells flagged (worth past SpeedCheck.Tolerance and twice its error)
    public const int SpeedWatch = 2;

    public static Verdict MapUse(BalanceGoals.Report r)
    {
        var all = r.MapUse.FirstOrDefault(b => b.Band == "All");
        if (all == null || all.Maps == 0) return new(Status.Missing, "–");
        double share = 100.0 * all.NobodyNearLevel / all.Maps;
        return new(Near(share, UnusedGood, UnusedWatch), $"{all.NobodyNearLevel} of {all.Maps} maps unused ({share:0.0}%)");
    }

    // The ranks the goal is for: 1-20,000
    public static IEnumerable<BalanceGoals.ProgressionBand> ProgressionBands(BalanceGoals.Report r) => r.Progression.Where(p => !p.Ranks.EndsWith("+"));

    public static Verdict Progression(BalanceGoals.Report r)
    {
        var worst = ProgressionBands(r).Where(p => double.IsFinite(p.MedianCorrelation)).OrderBy(p => p.MedianCorrelation).FirstOrDefault();
        if (worst == null) return new(Status.Missing, "–");
        return new(AtLeast(worst.MedianCorrelation, ProgressionGood, ProgressionWatch),
            $"lowest {worst.MedianCorrelation:0.00} (ranks {worst.Ranks})");
    }

    public static int BandLow(string band) => int.TryParse(band.Split('-')[0], out int low) ? low : -1;

    // The star ranges' best scores with as many maps each, against the mean of 6-13 stars, in %. Null: not in this report.
    public static Dictionary<string, double>? StarGaps(BalanceGoals.Report r)
    {
        var finite = r.StarCeilings.Where(s => double.IsFinite(s.SameMapsTop)).ToList();
        var middle = finite.Where(s => BandLow(s.Band) is >= 6 and < 13).ToList();
        if (middle.Count == 0) return null;
        double reference = middle.Average(s => s.SameMapsTop);
        return finite.ToDictionary(s => s.Band, s => (s.SameMapsTop / reference - 1) * 100);
    }

    public static Verdict StarCeiling(BalanceGoals.Report r)
    {
        var gaps = StarGaps(r);
        if (gaps == null) return new(Status.Missing, "not computed: run goals again");
        var judged = gaps.Where(g => BandLow(g.Key) is >= 4 and < 13).ToList();
        if (judged.Count == 0) return new(Status.Missing, "–");
        var worst = judged.OrderByDescending(g => Math.Abs(g.Value)).First();
        return new(Near(worst.Value, StarGood, StarWatch), $"furthest: {worst.Key} stars {worst.Value:+0.0;-0.0}%");
    }

    public static double KindGap(double value, double reference) => reference > 0 ? (value / reference - 1) * 100 : double.NaN;

    // The four kinds (not "None of these" and the 6+ star reference)
    public static IEnumerable<BalanceGoals.KindCeiling> Kinds(BalanceGoals.Report r) => r.KindCeilings.Take(4);

    public static Verdict KindCeiling(BalanceGoals.Report r)
    {
        var gaps = Kinds(r).SelectMany(k => new[] { (k.Kind, Gap: KindGap(k.TopSpecialists, k.SameCountTop)), (k.Kind, Gap: KindGap(k.Specialist100, k.SameCount100)) })
            .Where(g => double.IsFinite(g.Gap)).ToList();
        if (gaps.Count == 0) return new(Status.Missing, "–");
        var worst = gaps.OrderByDescending(g => Math.Abs(g.Gap)).First();
        return new(Near(worst.Gap, KindGood, KindWatch), $"furthest: {worst.Kind} {worst.Gap:+0.0;-0.0}%");
    }

    public const int LevelMinScores = 1000;

    // A kind's 90th percentile at an accuracy against all 6+ star maps there, in % (NaN: too few scores)
    public static double LevelGap(BalanceGoals.Report r, string kind, string accuracy)
    {
        var cell = r.Levels.FirstOrDefault(l => l.Kind == kind && l.Accuracy == accuracy);
        var all = r.Levels.LastOrDefault(l => l.Accuracy == accuracy);
        if (cell == null || all == null || cell.Scores < LevelMinScores || !(all.P90 > 0)) return double.NaN;
        return (cell.P90 / all.P90 - 1) * 100;
    }

    public static Verdict Levels(BalanceGoals.Report r)
    {
        var kinds = r.Levels.Select(l => l.Kind).Distinct().SkipLast(1).ToList();
        var gaps = kinds.SelectMany(k => r.Levels.Select(l => l.Accuracy).Distinct().Select(a => (Kind: k, Accuracy: a, Gap: LevelGap(r, k, a))))
            .Where(g => double.IsFinite(g.Gap)).ToList();
        if (gaps.Count == 0) return new(Status.Missing, "–");
        var worst = gaps.OrderByDescending(g => Math.Abs(g.Gap)).First();
        return new(Near(worst.Gap, LevelGood, LevelWatch), $"furthest: {worst.Kind} at {worst.Accuracy} {worst.Gap:+0.0;-0.0}%");
    }

    public static Verdict Curve(BalanceGoals.Report r)
    {
        if (r.Curve == null) return new(Status.Missing, "not computed: run goals again");
        var flagged = r.Curve.Groups.Where(g => g.Feature != "All" && (g.LevelFlag || g.ShapeFlag))
            .Select(g => $"{g.Feature.ToLowerInvariant()} {g.Name}").ToList();
        var status = flagged.Count == 0 ? Status.Good : flagged.Count <= CurveWatch ? Status.Watch : Status.Off;
        return new(status, flagged.Count == 0 ? "no group of maps off" : $"{flagged.Count} off: {string.Join(", ", flagged)}");
    }

    // The star ranges the flat elite score is for: 6 stars and up, with enough maps
    public static IEnumerable<EliteCheck.Band> EliteBands(EliteCheck.Report r) =>
        r.Bands.Where((b, i) => b.Maps >= EliteMinMaps && double.TryParse(b.Name.Split('-', '+')[0], System.Globalization.CultureInfo.InvariantCulture, out double low) && low >= EliteCheck.ReferenceLow);

    // The star ranges under 6 stars, with enough maps
    public static IEnumerable<EliteCheck.Band> StepBands(EliteCheck.Report r) =>
        r.Bands.Where(b => b.Maps >= EliteMinMaps && !EliteBands(r).Contains(b));

    public static Verdict Elite(BalanceGoals.Report r)
    {
        if (r.Elite == null) return new(Status.Missing, "not computed: run goals again");
        var bands = EliteBands(r.Elite).ToList();
        if (bands.Count == 0) return new(Status.Missing, "–");
        var worst = bands.OrderByDescending(b => Math.Abs(b.Gap)).First();
        var status = Near(worst.Gap * 100, EliteGood, EliteWatch);
        var high = StepBands(r.Elite).Where(b => b.Gap * 100 > -StepGood).ToList();
        if (high.Count > 0 && status == Status.Good) status = Status.Watch;
        string steps = high.Count == 0 ? "easier maps below it" : $"{string.Join(", ", high.Select(b => b.Name))} stars not below it";
        return new(status, $"furthest from 6 stars: {worst.Name} stars {worst.Gap * 100:+0.0;-0.0}%; {steps}");
    }

    public static Verdict Speed(BalanceGoals.Report r)
    {
        if (r.Speed == null) return new(Status.Missing, "not computed: run goals again");
        var flagged = r.Speed.Worth.Where(c => c.Flag && c.Modifier != "none" && c.Group == "All players").ToList();
        var status = flagged.Count == 0 ? Status.Good : flagged.Count <= SpeedWatch ? Status.Watch : Status.Off;
        var parts = new List<string> { flagged.Count == 0 ? "every modifier within 3% of normal speed"
            : string.Join(", ", flagged.Select(c => $"{c.Modifier} {c.Stars} stars {c.Value * 100:+0.0;-0.0}%")) };
        // The Acc AI's modifier predictions and the very top plays: Watch at most, the pay is judged by worth
        var tails = r.Speed.Tails?.Where(t => t.Flag).GroupBy(t => t.Modifier).Select(g => g.OrderBy(t => t.Plays).First()).ToList() ?? new();
        if (tails.Count > 0) parts.Add("over-represented in the top plays: " + string.Join(", ", tails.Select(t => $"{t.Modifier} {t.Count} of the best {t.Plays}")));
        int misses = r.Speed.Predictions?.Count(p => p.Flag) ?? 0;
        if (misses > 0) parts.Add($"Acc AI off for {misses} modifier and star groups");
        if ((tails.Count > 0 || misses > 0) && status == Status.Good) status = Status.Watch;
        return new(status, string.Join("; ", parts));
    }

    public static Verdict Compensation(BalanceGoals.Report r)
    {
        if (r.Curve?.Compensations is not { } groups) return new(Status.Missing, "not computed: run goals again");
        var flagged = groups.Where(g => g.Flag).ToList();
        var status = flagged.Count == 0 ? Status.Good : flagged.Count <= 1 ? Status.Watch : Status.Off;
        return new(status, flagged.Count == 0 ? "fast, slow, tech and linear maps all within 2%"
            : string.Join(", ", flagged.Select(g => $"{g.Group.Replace(" for their predicted acc", "")} {Math.Max(Math.Abs(g.TopWorth), Math.Abs(g.LowerWorth)) * 100:0.0}% off")));
    }
}
