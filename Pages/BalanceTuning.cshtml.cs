using Microsoft.AspNetCore.Mvc.RazorPages;
using portaBLe.Balance;
using System.Text.Json;

namespace portaBLe.Pages;

// Shows what the balancetune command saved
public class BalanceTuningModel : PageModel
{
    private readonly IWebHostEnvironment _env;

    public BalanceTuningModel(IWebHostEnvironment env)
    {
        _env = env;
    }

    public BalanceTuningResult? Result { get; set; }
    public PpFormulaResult? Formula { get; set; }
    public string ChartDataJson { get; set; } = "{}";

    // Where each constant lives in the code
    public static readonly Dictionary<string, string> Locations = new()
    {
        [nameof(RatingConstants.PassCalibration)] = "Scale in Analyzer PassRating.cs",
        [nameof(RatingConstants.OneSaberNerf)] = "OneHandNerf in Analyzer PassRating.cs",
        [nameof(RatingConstants.TechWeight)] = "TechWeight in RatingAPI Pp/PpFormula.cs (tech pp per tech rating)",
        [nameof(RatingConstants.AccScale)] = "Scale in RatingAPI Ratings/AccRating.cs (reference, not tuned)",
        [nameof(RatingConstants.AccOffset)] = "Offset in RatingAPI Ratings/AccRating.cs",
    };

    public static double Get(RatingConstants c, string name) => name switch
    {
        nameof(RatingConstants.PassCalibration) => c.PassCalibration,
        nameof(RatingConstants.OneSaberNerf) => c.OneSaberNerf,
        nameof(RatingConstants.TechWeight) => c.TechWeight,
        nameof(RatingConstants.AccScale) => c.AccScale,
        nameof(RatingConstants.AccOffset) => c.AccOffset,
        _ => 0,
    };

    // Median pp at the predicted acc in a star range, or null when the range has fewer than 10 maps
    public static double? BandPp(BalancePoint p, string band) => p.Bands.FirstOrDefault(b => b.Band == band && b.Maps >= 10)?.PpAtPredicted;

    public void OnGet()
    {
        Formula = PpFormulaSweep.LoadResult(_env.WebRootPath);
        Result = BalanceTuner.LoadResult(_env.WebRootPath);
        if (Result == null) return;

        ChartDataJson = JsonSerializer.Serialize(new
        {
            sweeps = Result.Sweeps.Select(s => new
            {
                knob = s.Knob,
                target = s.Target,
                round = s.Round,
                suggested = s.Suggested,
                values = s.Points.Select(p => p.Value),
                targets = s.Points.Select(p => p.Target),
                rankCorrelation = s.Points.Select(p => p.RankCorrelationTop1000),
            }),
        }, new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals });
    }
}
