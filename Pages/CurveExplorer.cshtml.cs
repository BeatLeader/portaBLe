using Microsoft.AspNetCore.Mvc.RazorPages;
using RatingAPI.Curves;
using RatingAPI.Pp;
using RatingAPI.Ratings;
using System.Text.Json;

namespace portaBLe.Pages;

// The acc curve of any predicted acc. The corrections that depend on the map (slider tilt, low note nerf, the pp formula's
// curve power and mid star bonus) are applied by the page's script, with the same formulas as CurveSettings and PpFormula.
public class CurveExplorerModel : PageModel
{
    public const double MinPredicted = 0.940;
    public const double MaxPredicted = 0.999;
    public const double Step = 0.0005;

    public string DataJson { get; set; } = "{}";
    public List<CurveRow> Table { get; set; } = new();

    public void OnGet()
    {
        var settings = CurveSettings.Current;
        var formula = PpFormula.Current;
        Table = settings.Table.OrderBy(r => r.PredictedAcc).ToList();

        int count = (int)Math.Round((MaxPredicted - MinPredicted) / Step) + 1;
        var curves = new List<object>(count);
        for (int i = 0; i < count; i++)
        {
            double predicted = Math.Round(MinPredicted + i * Step, 4);
            var row = settings.ParamsAt(predicted);
            curves.Add(new
            {
                predicted = predicted * 100,
                a = Math.Min(Math.Max(row.A, 0.951), 1.0) * 100,
                tapered = row.A < 0.9995,
                c = row.C,
                ratingC = row.RatingC ?? row.C,
                // What the acc rating divides by: acc pp is about curve(acc) / this value
                ratingRef = Math.Round(AccCurve.RatingValue(predicted, predicted + AccRating.Offset), 6),
                k = row.K,
                w = row.W,
                k2 = row.K2,
                p2 = row.P2,
                isDefault = row.IsDefault,
                points = PointsFor(predicted),
            });
        }

        DataJson = JsonSerializer.Serialize(new
        {
            enabled = settings.Enabled,
            basePoints = PointsFor(0),
            defaults = new { k = 4.86, w = 0.6, k2 = 2.88, p2 = 2.46 },
            // What the page's correction fields start at (accuracies in %)
            corrections = new
            {
                sliderTilt = settings.SliderTilt,
                sliderTiltRange = settings.SliderTiltRange * 100,
                // Not in the formula: a what-if
                accTopKnee = 99.0,
                accTopSlope = 0.8,
                accCurvePower = formula.AccCurvePower,
                lowStarCurvePower = formula.LowStarCurvePower,
                lowStarCurveStart = formula.LowStarCurveStart,
                lowStarCurveEnd = formula.LowStarCurveEnd,
                veryLowStarCurvePower = formula.VeryLowStarCurvePower,
                veryLowStarCurveStart = formula.VeryLowStarCurveStart,
                veryLowStarCurveEnd = formula.VeryLowStarCurveEnd,
                midStarTopBonus = formula.MidStarTopBonus,
                midStarTopStart = formula.MidStarTopStart,
                midStarTopFull = formula.MidStarTopFull,
                midStarTopFullEnd = formula.MidStarTopFullEnd,
                midStarTopEnd = formula.MidStarTopEnd,
                midStarTopAccBelow = formula.MidStarTopAccBelow * 100,
                midStarTopAccAbove = formula.MidStarTopAccAbove * 100,
                lowNoteStart = settings.LowNoteStart,
                lowNoteRefNotes = settings.LowNoteRefNotes,
                lowNoteRefMultiplier = settings.LowNoteRefMultiplier,
                lowNoteMinMultiplier = settings.LowNoteMinMultiplier,
                shortStart = settings.ShortStart,
                shortRefSpan = settings.ShortRefSpan,
                shortRefMultiplier = settings.ShortRefMultiplier,
                shortMinMultiplier = settings.ShortMinMultiplier,
                starAccuracy = Math.Round(PpCalculator.StarAccuracy * 100.0, 4),
                accOffset = AccRating.Offset * 100,
            },
            curves,
        });
    }

    // [accuracy %, value], from low to high. 0: the base curve.
    private static List<double[]> PointsFor(double predictedAcc) => AccCurve.Build(new CurveInputs(predictedAcc, 0, 0, 0))
        .OrderBy(p => p.x).Select(p => new[] { Math.Round(p.x * 100, 4), Math.Round(p.y, 5) }).ToList();
}
