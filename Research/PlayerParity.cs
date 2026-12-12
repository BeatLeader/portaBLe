using System.Text.Json;

namespace portaBLe.Research;

public readonly record struct NoteKey(int X, int Y, int Color, int CutDirection);

// How the players cut a note, from every replay of the map
public class PlayerNote
{
    private const int MinVotes = 3;
    // Share of the votes that must agree on the parity
    private const double ParityAgreement = 0.7;
    // Mean resultant length of the cut directions: about a 45 degree spread
    private const double DirectionAgreement = 0.7;

    public double Time { get; init; }
    public int Forehands { get; set; }
    public int Backhands { get; set; }
    public int Votes => Forehands + Backhands;
    public double Share => Votes > 0 ? (double)Math.Max(Forehands, Backhands) / Votes : 0;

    // Null: the players don't agree enough
    public bool? Forehand => Votes >= MinVotes && Math.Max(Forehands, Backhands) >= ParityAgreement * Votes ? Forehands > Backhands : null;

    // The direction the saber moves at the cut (0 right, 90 up)
    public AngleSum Direction { get; } = new();
    public bool HasDirection => Direction.Count >= MinVotes && Direction.Agreement >= DirectionAgreement;

    // The controller's roll at the cut, relative to the replay's average: wrist rotation. Both signs, as the hand's frame may
    // be mirrored.
    public AngleSum RollMinus { get; } = new();
    public AngleSum RollPlus { get; } = new();
    public static double? RollOf(AngleSum roll) => roll.Count >= MinVotes ? roll.Degrees : null;
}

// Averages angles as unit vectors
public class AngleSum
{
    private double x, y;
    public int Count { get; private set; }

    public void Add(double radians)
    {
        x += Math.Cos(radians);
        y += Math.Sin(radians);
        Count++;
    }

    public double Degrees => (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    // 1 when every angle is the same, 0 when they cancel out
    public double Agreement => Count > 0 ? Math.Sqrt(x * x + y * y) / Count : 0;
}

// The parity and direction players cut a map's notes with. BLReplaysPrepare writes, for every cut, the saber's direction in the
// hand's own frame: forehands and backhands are opposite there, whatever the note.
public class PlayerParity
{
    private const double MatchSeconds = 0.05;
    // Cuts further than about 70 degrees from both the forehand and the backhand don't vote
    private const double ConfidentCos = 0.35;
    private const int MinArrows = 10;

    // What BLReplaysPrepare writes per leaderboard. Notes: [seconds, note id, hand, degrees in the hand's frame, degrees on
    // screen (newer files)].
    private record ParityFile(List<ParityReplay> Replays);
    private record ParityReplay(List<float[]> Notes);

    private record Cut(NoteKey Note, double Time, int Hand, double HandAngle, double ScreenAngle);

    private readonly Dictionary<NoteKey, List<PlayerNote>> notes = new();

    public int Replays { get; private set; }
    public IEnumerable<PlayerNote> Notes => notes.Values.SelectMany(n => n);

    public static PlayerParity FromFile(string path)
    {
        var parity = new PlayerParity();
        var file = JsonSerializer.Deserialize<ParityFile>(File.ReadAllText(path));
        var byTime = new Dictionary<(NoteKey, int Milliseconds), PlayerNote>();
        foreach (var replay in file?.Replays ?? new())
        {
            var cuts = replay.Notes.Select(Read).OfType<Cut>().ToList();
            if (cuts.Count == 0) continue;
            parity.Replays++;
            for (int hand = 0; hand < 2; hand++) AddHand(byTime, cuts.Where(c => c.Hand == hand).ToList());
        }
        foreach (var notesOfKey in byTime.GroupBy(n => n.Key.Item1)) parity.notes[notesOfKey.Key] = notesOfKey.Select(n => n.Value).ToList();
        return parity;
    }

    public PlayerNote? Find(NoteKey key, double seconds) => !notes.TryGetValue(key, out var candidates) ? null
        : candidates.Where(n => Math.Abs(n.Time - seconds) <= MatchSeconds).MinBy(n => Math.Abs(n.Time - seconds));

    // Null: not a normal note, or cut with the wrong saber
    private static Cut? Read(float[] row)
    {
        const int burstSliderElement = 7, mappingExtensions = 100000;
        if (row.Length < 4) return null;
        int id = (int)row[1];
        if (id <= 0 || id >= mappingExtensions || id / 10000 == burstSliderElement) return null;
        var note = new NoteKey(id / 1000 % 10, id / 100 % 10, id / 10 % 10, id % 10);
        int hand = (int)row[2];
        if (hand != note.Color) return null;
        return new Cut(note, row[0], hand, row[3] * Math.PI / 180, row.Length >= 5 ? row[4] * Math.PI / 180 : double.NaN);
    }

    private static void AddHand(Dictionary<(NoteKey, int), PlayerNote> notes, List<Cut> cuts)
    {
        if (ForehandAngle(cuts) is not double forehand) return;
        var onScreen = cuts.Where(c => !double.IsNaN(c.ScreenAngle)).ToList();
        double meanMinus = Math.Atan2(onScreen.Sum(c => Math.Sin(c.ScreenAngle - c.HandAngle)), onScreen.Sum(c => Math.Cos(c.ScreenAngle - c.HandAngle)));
        double meanPlus = Math.Atan2(onScreen.Sum(c => Math.Sin(c.ScreenAngle + c.HandAngle)), onScreen.Sum(c => Math.Cos(c.ScreenAngle + c.HandAngle)));

        foreach (var cut in cuts)
        {
            var key = (cut.Note, (int)Math.Round(cut.Time * 1000));
            if (!notes.TryGetValue(key, out var note)) notes[key] = note = new PlayerNote { Time = cut.Time };
            if (!double.IsNaN(cut.ScreenAngle))
            {
                note.Direction.Add(cut.ScreenAngle);
                note.RollMinus.Add(cut.ScreenAngle - cut.HandAngle - meanMinus);
                note.RollPlus.Add(cut.ScreenAngle + cut.HandAngle - meanPlus);
            }
            double towardsForehand = Math.Cos(cut.HandAngle - forehand);
            if (Math.Abs(towardsForehand) < ConfidentCos) continue;
            if (towardsForehand > 0) note.Forehands++;
            else note.Backhands++;
        }
    }

    // A replay's forehand direction in a hand's frame. Every arrow gives the axis (the mean of the doubled angles), then its
    // forehand end is the one with the down arrows. Down arrows alone fail on maps that roll the wrist, where many are cut as
    // backhands. Null: no clear axis.
    private static double? ForehandAngle(List<Cut> cuts)
    {
        var arrows = cuts.Where(c => c.Note.CutDirection != 8).ToList();
        if (arrows.Count < MinArrows) return null;
        double x = arrows.Sum(c => Math.Cos(2 * c.HandAngle)), y = arrows.Sum(c => Math.Sin(2 * c.HandAngle));
        if (Math.Sqrt(x * x + y * y) / arrows.Count < 0.5) return null;

        double axis = Math.Atan2(y, x) / 2;
        int downVotes = 0;
        foreach (var cut in arrows)
        {
            int vote = cut.Note.CutDirection switch { 1 or 6 or 7 => 1, 0 or 4 or 5 => -1, _ => 0 };
            double alongAxis = Math.Cos(cut.HandAngle - axis);
            if (Math.Abs(alongAxis) >= ConfidentCos) downVotes += alongAxis > 0 ? vote : -vote;
        }
        return downVotes == 0 ? null : downVotes > 0 ? axis : axis + Math.PI;
    }
}
