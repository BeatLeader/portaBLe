using Microsoft.EntityFrameworkCore;
using portaBLe.DB;
using portaBLe.Refresh;
using RatingAPI.AccAi;
using System.Globalization;

namespace portaBLe.Research;

// Whether RatingAPI runs the Acc AI as its training did: the predictions of a training's predictions_val_*.csv, done again
// through RatingAPI on the same maps. The model is the embedded one, or ACCAI_MODEL's. The CSV's Prediction is the average of
// the predicted notes as acc ((100 + 15 x note) / 115), over the notes the replays trust; RatingAPI's is over every note of
// the map file, so small differences are expected, a windowing or padding bug isn't small.
public static class AccAiCheck
{
    public static async Task Run(AppContext db, string csvPath, int maxNotes, int count)
    {
        var rows = File.ReadLines(csvPath).Skip(1).Select(line => line.Split(','))
            .Select(c => (Id: c[0], Prediction: double.Parse(c[2], CultureInfo.InvariantCulture), Notes: int.Parse(c[7])))
            .Where(r => r.Notes < maxNotes).OrderBy(r => r.Notes).Take(count).ToList();
        var ids = rows.Select(r => r.Id).ToHashSet();
        var leaderboards = await db.Leaderboards.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id);
        Console.WriteLine($"Model: {Environment.GetEnvironmentVariable("ACCAI_MODEL") ?? "embedded model_sleep_bl.onnx"}");
        Console.WriteLine($"{"leaderboard",-10}{"csv notes",10}{"map notes",10}{"csv pred %",12}{"RatingAPI %",13}{"diff",9}");
        var diffs = new List<double>();
        foreach (var row in rows)
        {
            if (!leaderboards.TryGetValue(row.Id, out var lb) || MapFiles.Load(lb) is not { } map)
            {
                Console.WriteLine($"{row.Id,-10} not in the database or no map file");
                continue;
            }
            var prediction = AccPredictor.Predict(map.Data);
            double mean = prediction.NoteAccs.Average(a => (double)a);
            double percent = (100 + 15 * mean) / 115 * 100;
            diffs.Add(percent - row.Prediction);
            Console.WriteLine($"{row.Id,-10}{row.Notes,10}{prediction.NoteAccs.Count,10}{row.Prediction,12:0.0000}{percent,13:0.0000}{percent - row.Prediction,+9:+0.0000;-0.0000}");
        }
        if (diffs.Count > 0)
        {
            Console.WriteLine($"{diffs.Count} maps: mean diff {diffs.Average():+0.0000;-0.0000}, mean |diff| {diffs.Average(Math.Abs):0.0000}, max |diff| {diffs.Max(Math.Abs):0.0000} (acc %)");
        }
    }
}
