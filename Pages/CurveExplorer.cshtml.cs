using Microsoft.AspNetCore.Mvc.RazorPages;
using RatingAPI.Curves;
using RatingAPI.Ratings;
using System.Text.Json;

namespace portaBLe.Pages;

// The acc curve of any predicted acc and slider share: the base curve with the slider tilt (CurveSettings), built by the page's
// script with the same formula as AccCurve.Build
public class CurveExplorerModel : PageModel
{
    public string DataJson { get; set; } = "{}";

    public void OnGet()
    {
        var settings = CurveSettings.Current;
        DataJson = JsonSerializer.Serialize(new
        {
            enabled = settings.Enabled,
            // [accuracy %, value], from low to high
            basePoints = AccCurve.BaseTable.Where(p => p.x >= 0.6).OrderBy(p => p.x)
                .Select(p => new[] { Math.Round(p.x * 100, 4), AccCurve.BaseValue(p.x) }).ToList(),
            sliderTilt = settings.SliderTilt,
            sliderTiltRange = settings.SliderTiltRange * 100,
            accOffset = AccRating.Offset * 100,
        });
    }
}
