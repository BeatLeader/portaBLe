using portaBLe.DB;
using portaBLe.Refresh.Leaderboards;

namespace portaBLe.Pages;

// A map's tags (TagsRefresh) for the pages: its type from RatingAPI's tagging model (acc, tech,
// midspeed, speed, extreme) and Linear, Fitbeat, Bomb Reset and Inline from the Analyzer's counts
public static class MapTags
{
    public record Tag(string Key, string Label, string Css, string Tooltip);

    public static readonly Tag[] All =
    {
        new("acc", "Acc", "map-tag-acc", "Map type (RatingAPI's tagging model on the acc, tech and pass ratings): accuracy"),
        new("tech", "Tech", "map-tag-tech", "Map type (RatingAPI's tagging model on the acc, tech and pass ratings): tech"),
        new("midspeed", "Midspeed", "map-tag-midspeed", "Map type (RatingAPI's tagging model on the acc, tech and pass ratings): midspeed"),
        new("speed", "Speed", "map-tag-speed", "Map type (RatingAPI's tagging model on the acc, tech and pass ratings): speed"),
        new("extreme", "Extreme", "map-tag-extreme", "Map type (RatingAPI's tagging model on the acc, tech and pass ratings): extreme"),
        new("linear", "Linear", "map-tag-trait", $"At least {TagsRefresh.LinearPercentThreshold:P0} of the swings are linear"),
        new("fitbeat", "Fitbeat", "map-tag-trait", "Dense dodge and crouch walls for its length"),
        new("bombreset", "Bomb Reset", "map-tag-trait", $"At least {TagsRefresh.BombResetsPerMinuteThreshold:0.#} bomb resets per minute"),
        new("inline", "Inline", "map-tag-trait", $"At least {TagsRefresh.InlinesPerMinuteThreshold:0.#} inlines per minute (a note at most 1/4 beat behind another (either color) in the same column and row, hidden by it)"),
    };

    // The map type tags (one per map, from MapType); the others are traits a map can have any number of
    public static bool IsMapType(string key) => key is "acc" or "tech" or "midspeed" or "speed" or "extreme";

    // The valid tag keys of a comma separated list (the scores graphs' tags parameter), in MapTags.All order: the included
    // ones, and the excluded ones written with a leading "-" (speed,-linear)
    public static (string[] Include, string[] Exclude) ParseKeys(string? keys)
    {
        var set = (keys ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        return (All.Where(t => set.Contains(t.Key)).Select(t => t.Key).ToArray(),
            All.Where(t => set.Contains("-" + t.Key)).Select(t => t.Key).ToArray());
    }

    public static IEnumerable<Tag> Of(Leaderboard lb)
    {
        foreach (var tag in All)
        {
            bool has = tag.Key switch
            {
                "linear" => lb.IsLinear,
                "fitbeat" => lb.IsFitbeat,
                "bombreset" => lb.IsBombReset,
                "inline" => lb.IsInline,
                _ => lb.MapType == tag.Key,
            };
            if (has) yield return tag;
        }
    }

    // The leaderboards with that tag (a Key of All; anything else: all of them)
    public static IQueryable<Leaderboard> Filter(IQueryable<Leaderboard> query, string? key) => key switch
    {
        "linear" => query.Where(l => l.IsLinear),
        "fitbeat" => query.Where(l => l.IsFitbeat),
        "bombreset" => query.Where(l => l.IsBombReset),
        "inline" => query.Where(l => l.IsInline),
        _ when key != null && IsMapType(key) => query.Where(l => l.MapType == key),
        _ => query,
    };

    // The badges of a map
    public static Microsoft.AspNetCore.Html.IHtmlContent Badges(Leaderboard lb)
    {
        var html = string.Join(" ", Of(lb).Select(t =>
            $"<span class=\"map-tag {t.Css}\" title=\"{System.Net.WebUtility.HtmlEncode(t.Tooltip)}\">{t.Label}</span>"));
        return new Microsoft.AspNetCore.Html.HtmlString(html + ManualBadge(lb));
    }

    // The manual tag filters of the Leaderboards page, besides the map types
    public static readonly (string Key, string Label)[] ManualFilters =
    {
        ("any", "Tagged by hand"),
        ("same", "By hand = model"),
        ("different", "By hand \u2260 model"),
        ("none", "Not tagged by hand"),
    };

    // The maps tagged by hand as that type, or one of ManualFilters (anything else: all of them). voted: the tags given by the
    // site's votes (TagVotes.Winners), which replace the database's.
    public static IQueryable<Leaderboard> FilterManual(IQueryable<Leaderboard> query, string? key, IReadOnlyDictionary<string, string> voted)
    {
        var ids = voted.Keys.ToArray();
        var idsAndTypes = voted.Select(v => v.Key + ":" + v.Value).ToArray();
        var idsOfKey = voted.Where(v => v.Value == key).Select(v => v.Key).ToArray();
        return key switch
        {
            "any" => query.Where(l => l.ManualMapType != null || ids.Contains(l.Id)),
            "same" => query.Where(l => ids.Contains(l.Id) ? idsAndTypes.Contains(l.Id + ":" + l.MapType) : l.ManualMapType != null && l.ManualMapType == l.MapType),
            "different" => query.Where(l => ids.Contains(l.Id) ? !idsAndTypes.Contains(l.Id + ":" + l.MapType) : l.ManualMapType != null && l.ManualMapType != l.MapType),
            "none" => query.Where(l => l.ManualMapType == null && !ids.Contains(l.Id)),
            _ when key != null && IsMapType(key) => query.Where(l => ids.Contains(l.Id) ? idsOfKey.Contains(l.Id) : l.ManualMapType == key),
            _ => query,
        };
    }

    // The type the map was tagged by hand, checked against the model's. Nothing when it wasn't.
    private static string ManualBadge(Leaderboard lb)
    {
        if (All.FirstOrDefault(t => t.Key == lb.ManualMapType) is not Tag manual) return "";
        bool same = lb.ManualMapType == lb.MapType;
        string title = same ? "Tagged by hand (on BeatLeader or by the Tags page's votes), the same as the tagging model" : $"Tagged {manual.Label} by hand (on BeatLeader or by the Tags page's votes), the tagging model says {lb.MapType ?? "nothing"}";
        return $" <span class=\"map-tag map-tag-manual {manual.Css}\" title=\"{title}\">{(same ? "\u2713" : "\u2717")} Manual: {manual.Label}</span>";
    }
}
