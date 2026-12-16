using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Services;
using System.Globalization;
using System.Text;

namespace portaBLe.Pages;

// The maps' types: the tagging model's, the one tagged by hand on BeatLeader, and the visitors' votes
public class TagsModel : BasePageModel
{
    private const int PageSize = 25;
    private const string VoterCookie = "portaBLe_voter";

    private readonly TagVotes _votes;

    public TagsModel(DatabaseService dbService, TagVotes votes) : base(dbService) => _votes = votes;

    // Votes: by tag. Top: the tag with the most, null without votes or when tied. Mine: the visitor's.
    public record Row(Leaderboard Map, Dictionary<string, int> Votes, string? Mine)
    {
        // The tag given by the votes, and the manual one: that, or else BeatLeader's
        public string? Voted => TagVotes.Winner(Votes);
        public string? Manual => Voted ?? Map.ManualMapType;
        public int Total => Votes.Values.Sum();
        public string? Top => Votes.Count > 0 && Votes.Values.Count(v => v == Votes.Values.Max()) == 1 ? Votes.MaxBy(v => v.Value).Key : null;
    }

    public static readonly MapTags.Tag[] Types = MapTags.All.Where(t => MapTags.IsMapType(t.Key)).ToArray();

    public static readonly (string Key, string Label, Func<Row, bool> Matches)[] Filters =
    {
        ("different", "Expected \u2260 manual", r => r.Manual != null && r.Manual != r.Map.MapType),
        ("nomanual", "No manual tag", r => r.Manual == null),
        ("voted", "Voted on", r => r.Total > 0),
        ("tagged", "Manual tag from votes", r => r.Voted != null),
        ("votesdiffer", "Votes \u2260 expected", r => r.Top != null && r.Top != r.Map.MapType),
        ("notmine", "I haven't voted on", r => r.Mine == null),
        ("mine", "My votes", r => r.Mine != null),
    };

    public static readonly (string Key, string Label)[] Sorts =
    {
        ("stars", "Most stars"), ("starsasc", "Fewest stars"), ("votes", "Most votes"), ("name", "Name"),
    };

    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Filter { get; set; }
    [BindProperty(SupportsGet = true)] public string? Expected { get; set; }
    [BindProperty(SupportsGet = true)] public string? Manual { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sort { get; set; }

    public List<Row> Rows { get; private set; } = new();
    public int TotalRecords { get; private set; }
    public int TotalPages { get; private set; }
    public int CurrentPage { get; private set; } = 1;

    public bool HasFilters => !string.IsNullOrEmpty(Search) || Filter != null || Expected != null || Manual != null;

    public async Task OnGetAsync(int currentPage = 1, string? db = null)
    {
        SelectDatabase(db);
        if (!Filters.Any(f => f.Key == Filter)) Filter = null;
        if (!Types.Any(t => t.Key == Expected)) Expected = null;
        if (!Types.Any(t => t.Key == Manual)) Manual = null;
        if (!Sorts.Any(s => s.Key == Sort)) Sort = Sorts[0].Key;

        IEnumerable<Row> rows = await ReadRows();
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var search = Search.Trim();
            rows = rows.Where(r => Contains(r.Map.Name, search) || Contains(r.Map.Mapper, search));
        }
        if (Filter != null) rows = rows.Where(Filters.First(f => f.Key == Filter).Matches);
        if (Expected != null) rows = rows.Where(r => r.Map.MapType == Expected);
        if (Manual != null) rows = rows.Where(r => r.Manual == Manual);
        // The id last: maps that tie stay on the same page
        var sorted = (Sort switch
        {
            "starsasc" => rows.OrderBy(r => r.Map.Stars),
            "votes" => rows.OrderByDescending(r => r.Total).ThenByDescending(r => r.Map.Stars),
            "name" => rows.OrderBy(r => r.Map.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(r => r.Map.Stars),
            _ => rows.OrderByDescending(r => r.Map.Stars),
        }).ThenBy(r => r.Map.Id, StringComparer.Ordinal).ToList();

        TotalRecords = sorted.Count;
        TotalPages = (TotalRecords + PageSize - 1) / PageSize;
        CurrentPage = Math.Clamp(currentPage, 1, Math.Max(TotalPages, 1));
        Rows = sorted.Skip((CurrentPage - 1) * PageSize).Take(PageSize).ToList();
    }

    // Votes for a type, or takes the vote back without one. Answers the map's votes.
    public async Task<IActionResult> OnPostVoteAsync(string? id, string? tag, string? db = null)
    {
        SelectDatabase(db);
        if (string.IsNullOrEmpty(tag)) tag = null;
        if (id == null || (tag != null && !Types.Any(t => t.Key == tag))) return BadRequest();
        Leaderboard? map;
        using (var context = GetDbContext())
        {
            map = await context.Leaderboards.AsNoTracking().Where(l => l.Id == id).Select(l => new Leaderboard { Id = l.Id, ManualMapType = l.ManualMapType }).FirstOrDefaultAsync();
        }
        if (map == null) return NotFound();

        var voter = Voter;
        if (voter == null)
        {
            voter = Guid.NewGuid().ToString("N");
            Response.Cookies.Append(VoterCookie, voter, new CookieOptions
            {
                HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, MaxAge = TimeSpan.FromDays(365),
            });
        }
        _votes.Set(id, voter, tag);
        var row = new Row(map, _votes.CountsOf(id), tag);
        return new JsonResult(new { votes = row.Votes, mine = tag, manual = row.Manual, voted = row.Voted != null });
    }

    // Every map voted on. RatingAPI/Training/train_tagging_model.py --tag-votes reads Id and VotedTag.
    public async Task<IActionResult> OnGetExportAsync(string? db = null)
    {
        SelectDatabase(db);
        var csv = new StringBuilder("Id,Name,Difficulty,Mode,Expected,Manual," + string.Join(',', Types.Select(t => t.Label)) + ",VotedTag\n");
        foreach (var r in (await ReadRows()).Where(r => r.Total > 0).OrderByDescending(r => r.Total).ThenBy(r => r.Map.Id, StringComparer.Ordinal))
        {
            var cells = new[] { r.Map.Id, r.Map.Name, r.Map.DifficultyName, r.Map.ModeName, r.Map.MapType, r.Map.ManualMapType }
                .Concat(Types.Select(t => r.Votes.GetValueOrDefault(t.Key).ToString(CultureInfo.InvariantCulture))).Append(r.Voted);
            csv.AppendJoin(',', cells.Select(CsvCell)).Append('\n');
        }
        return File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv", "tag-votes.csv");
    }

    // The visitor's random id, null before their first vote
    private string? Voter => Guid.TryParseExact(Request.Cookies[VoterCookie], "N", out var id) ? id.ToString("N") : null;

    private async Task<List<Row>> ReadRows()
    {
        using var context = GetDbContext();
        var maps = await context.Leaderboards.AsNoTracking().Select(l => new Leaderboard
        {
            Id = l.Id, Name = l.Name, Mapper = l.Mapper, Cover = l.Cover, ModeName = l.ModeName, DifficultyName = l.DifficultyName,
            Stars = l.Stars, PassRating = l.PassRating, AccRating = l.AccRating, TechRating = l.TechRating,
            MapType = l.MapType, ManualMapType = l.ManualMapType,
        }).ToListAsync();
        var votes = _votes.Counts();
        var mine = Voter is string voter ? _votes.Of(voter) : new();
        return maps.Select(m => new Row(m, votes.GetValueOrDefault(m.Id) ?? new(), mine.GetValueOrDefault(m.Id))).ToList();
    }

    private static bool Contains(string? text, string search) => text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

    // Quoted when needed. Song names starting like a formula would run as one in a spreadsheet.
    private static string CsvCell(string? text)
    {
        text ??= "";
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
        return text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }
}
