namespace portaBLe.Balance.Reweighting;

// What the acc reweighter did, saved as JSON (AccReweighter.FileName)
public class ReweightResult
{
    public DateTime GeneratedAt { get; set; }
    public string WorthMeasure { get; set; } = "";
    public Dictionary<string, object?> Settings { get; set; } = new();

    // Phase 1: fitted on half the players, checked on the other half (HeldOutSpread), for every split
    public List<ReweightStep> HeldOut { get; set; } = new();
    // Phase 2: every player, then the slope correction's search
    public List<ReweightStep> Fit { get; set; } = new();
    public List<ReweightStep> SlopeCorrections { get; set; } = new();
    // The multipliers stored (the start's: nothing changed)
    public ReweightStep Stored { get; set; } = new();
    // The points that failed the balance guard at the real stars before it, strongest first
    public List<ReweightStep> Rejected { get; set; } = new();
    // How far the multipliers stored are from failing each part of the balance guard (empty: nothing changed)
    public Dictionary<string, double> GuardMargins { get; set; } = new();

    // How many maps each limiter cut
    public int WorthLimited { get; set; }
    public int TopPlayLimited { get; set; }
    public int TopPlayShareLimited { get; set; }
    // The maps whose acc rating changed, lowest multiplier first
    public List<ReweightedMap> Maps { get; set; } = new();
}

// A ReweightPoint without its multipliers
public class ReweightStep
{
    public int Split { get; set; } = -1;
    public int Pass { get; set; }
    public double Strength { get; set; }
    public double[] SlopeCorrection { get; set; } = Array.Empty<double>();
    public BalanceStats Balance { get; set; } = new();
    public bool GuardOk { get; set; }
    public double? HeldOutSpread { get; set; }
    public int MapsChanged { get; set; }
    public double MeanChange { get; set; }

    public static ReweightStep Of(ReweightPoint p) => new()
    {
        Split = p.Split,
        Pass = p.Pass,
        Strength = p.Strength,
        SlopeCorrection = p.SlopeCorrection,
        Balance = p.Balance,
        GuardOk = p.GuardOk,
        HeldOutSpread = p.HeldOutSpread,
        MapsChanged = p.MapsChanged,
        MeanChange = p.MeanChange,
    };
}

public class ReweightedMap
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Difficulty { get; set; }
    public string? Mode { get; set; }
    public double Multiplier { get; set; }
    // Null: no worth
    public double? WorthBefore { get; set; }
    public double? WorthAfter { get; set; }
    // What its kind of map is worth, and what the fit aimed its worth at
    public double? KindWorth { get; set; }
    public double? Target { get; set; }
    public bool WorthLimited { get; set; }
    public bool TopPlayLimited { get; set; }
    public bool TopPlayShareLimited { get; set; }
}
