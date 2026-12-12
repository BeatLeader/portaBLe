namespace portaBLe.Research;

// How the Analyzer's swings compare with the players' over any number of maps
public class ParityCounts
{
    public AgreementCounts All { get; } = new();
    // The swings with bombs before them on the hand's side
    public AgreementCounts AfterBombs { get; } = new();
    public int MultiNoteSwings { get; set; }
    // Multi-note swings the players cut with two parities: they swung twice
    public int SplitByPlayers { get; set; }
    public SortedDictionary<string, DirectionErrors> Directions { get; } = new();

    // The players reset on at least a quarter of the swings
    public bool IsResetHeavy => All.Pairs >= 20 && All.PlayerResets >= 0.25 * All.Pairs;

    public void AddDirection(string kind, double error)
    {
        if (!Directions.TryGetValue(kind, out var errors)) Directions[kind] = errors = new DirectionErrors();
        errors.Add(error);
    }

    public void Add(ParityCounts other)
    {
        All.Add(other.All);
        AfterBombs.Add(other.AfterBombs);
        MultiNoteSwings += other.MultiNoteSwings;
        SplitByPlayers += other.SplitByPlayers;
        foreach (var (kind, errors) in other.Directions)
        {
            if (!Directions.TryGetValue(kind, out var own)) Directions[kind] = own = new DirectionErrors();
            own.Add(errors);
        }
    }

    public object Summary() => new
    {
        Parity = All.Summary(),
        AfterBombs = AfterBombs.Summary(),
        MultiNoteSwings,
        SplitByPlayers,
        Directions = Directions.ToDictionary(d => d.Key, d => d.Value.Summary()),
    };
}

public class AgreementCounts
{
    private int swings, sameParity, analyzerResets, sameResets;

    // Swings whose previous one also has a player parity, so a reset (the same parity twice) can be seen
    public int Pairs { get; private set; }
    public int PlayerResets { get; private set; }

    public double Agreement => Share(sameParity, swings);
    public double ResetPrecision => Share(sameResets, analyzerResets);
    public double ResetRecall => Share(sameResets, PlayerResets);

    public void AddSwing(bool same)
    {
        swings++;
        if (same) sameParity++;
    }

    public void AddPair(bool playerReset, bool analyzerReset)
    {
        Pairs++;
        if (playerReset) PlayerResets++;
        if (analyzerReset) analyzerResets++;
        if (playerReset && analyzerReset) sameResets++;
    }

    public void Add(AgreementCounts other)
    {
        swings += other.swings;
        sameParity += other.sameParity;
        Pairs += other.Pairs;
        PlayerResets += other.PlayerResets;
        analyzerResets += other.analyzerResets;
        sameResets += other.sameResets;
    }

    public object Summary() => new
    {
        Swings = swings,
        Agreement = Math.Round(Agreement, 4),
        Pairs,
        PlayerResets,
        AnalyzerResets = analyzerResets,
        ResetPrecision = Math.Round(ResetPrecision, 4),
        ResetRecall = Math.Round(ResetRecall, 4),
        ResetF1 = Math.Round(Share(2 * sameResets, analyzerResets + PlayerResets), 4),
    };

    private static double Share(int part, int total) => total > 0 ? (double)part / total : 0;
}

// Degrees from the players' cut direction to the Analyzer's swing direction, counter-clockwise
public class DirectionErrors
{
    private int within15, within30, within45, reversed;
    private double sum, sumOfSizes, sumOfSquares;

    public int Count { get; private set; }
    public double MeanSize => Average(sumOfSizes);
    public double Within30 => Average(within30);
    public double Reversed => Average(reversed);

    public void Add(double error)
    {
        double size = Math.Abs(error);
        Count++;
        sum += error;
        sumOfSizes += size;
        sumOfSquares += size * size;
        if (size <= 15) within15++;
        if (size <= 30) within30++;
        if (size <= 45) within45++;
        if (size > 90) reversed++;
    }

    public void Add(DirectionErrors other)
    {
        Count += other.Count;
        sum += other.sum;
        sumOfSizes += other.sumOfSizes;
        sumOfSquares += other.sumOfSquares;
        within15 += other.within15;
        within30 += other.within30;
        within45 += other.within45;
        reversed += other.reversed;
    }

    public object Summary() => new
    {
        Swings = Count,
        MeanError = Math.Round(MeanSize, 4),
        RmsError = Math.Round(Math.Sqrt(Average(sumOfSquares)), 4),
        MeanSigned = Math.Round(Average(sum), 4),
        Within15 = Math.Round(Average(within15), 4),
        Within30 = Math.Round(Within30, 4),
        Within45 = Math.Round(Average(within45), 4),
        Reversed = Math.Round(Reversed, 4),
    };

    private double Average(double total) => Count > 0 ? total / Count : 0;
}
