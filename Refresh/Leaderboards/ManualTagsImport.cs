using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using portaBLe.DB;

namespace portaBLe.Refresh.Leaderboards;

// The map types tagged by hand, on BeatLeader or by the votes of the Tags page, from the label cache of RatingAPI/Training/train_tagging_model.py
public static class ManualTagsImport
{
    private static readonly string LabelsFile = Path.Combine("RatingAPI", "Training", "labeled_maps.csv");

    // BeatLeader's category bits, the highest first: a map with several gets that one, as in the training
    private static readonly (int Bit, string Type)[] Categories = { (128, "extreme"), (8, "speed"), (4, "midspeed"), (2, "tech"), (1, "acc") };

    public static async Task Run(AppContext dbContext)
    {
        var tags = Read(LabelsFile);
        var leaderboards = await dbContext.Leaderboards.Select(l => new Leaderboard { Id = l.Id, MapType = l.MapType }).ToListAsync();
        // Every map, so the tags removed from the file are too
        foreach (var lb in leaderboards) lb.ManualMapType = tags.GetValueOrDefault(lb.Id);
        await dbContext.BulkUpdateAsync(leaderboards, l => new { l.ManualMapType });

        var tagged = leaderboards.Where(l => l.ManualMapType != null).ToList();
        Console.WriteLine($"Manual tags: {tagged.Count} of {tags.Count} imported, the tagging model agrees on {tagged.Count(l => l.ManualMapType == l.MapType)}");
        foreach (var type in tagged.GroupBy(l => l.ManualMapType)) Console.WriteLine($"  {type.Key}: {type.Count()}, model agrees on {type.Count(l => l.ManualMapType == l.MapType)}");
    }

    private static Dictionary<string, string> Read(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"No {path}: run train_tagging_model.py --cache-only first (RatingAPI/README.md)");
        using var parser = new TextFieldParser(path) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(",");
        var header = parser.ReadFields()!;
        int id = Array.IndexOf(header, "Id"), type = Array.IndexOf(header, "Type"), manual = Array.IndexOf(header, "Manual"), voted = Array.IndexOf(header, "VotedTag");

        var tags = new Dictionary<string, string>();
        while (!parser.EndOfData)
        {
            var row = parser.ReadFields()!;
            // The Tags page's votes replace BeatLeader's tag
            if (voted >= 0 && row[voted] != "")
            {
                tags[row[id]] = row[voted];
                continue;
            }
            int bits = int.Parse(row[type]);
            if (row[manual] == "1" && Categories.FirstOrDefault(c => (bits & c.Bit) != 0).Type is string category) tags[row[id]] = category;
        }
        return tags;
    }
}
