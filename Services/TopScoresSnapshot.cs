using System.Collections.Concurrent;

namespace portaBLe.Services;

// Every score of a database with what the Top Scores page shows, best pp first, as compact columns (about 120 MB
// for 4.4 million): the acc is rounded to 0.0015%, acc and pass pp to 0.1pp and dates to the day
public class TopScoresSnapshot
{
    public const int MaxWeighted = 10000;   // later scores of a player weigh 0, as in ScoresPlayersRefresh
    private const int MaxSortOrders = 4;    // kept (17 MB each)
    private static readonly DateTime DayZero = new(2015, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly float[] Weights = Enumerable.Range(0, MaxWeighted).Select(i => MathF.Pow(0.965f, i)).ToArray();

    public record PlayerInfo(string Id, string Name, int Rank);
    public record MapInfo(string Id, string Name, string Mapper, string Difficulty, string Mode);

    public string DbPath = "";
    // The version of the database it was made from
    public string ContentStamp = "";
    internal (long Ticks, long Length) FileStamp;
    public DateTime BuiltAtUtc;
    public double BuildSeconds;

    public PlayerInfo[] Players = Array.Empty<PlayerInfo>();
    public MapInfo[] Maps = Array.Empty<MapInfo>();
    public string[] Modifiers = Array.Empty<string>();
    // [map * 4 + speed], speed: 0 none, 1 SS, 2 FS, 3 SF
    public float[] MapStars = Array.Empty<float>();
    public float[] MapPredictedAcc = Array.Empty<float>();

    // One entry per score
    public int Count;
    public int[] Player = Array.Empty<int>();
    public ushort[] Map = Array.Empty<ushort>();
    public ushort[] ModifiersAndFc = Array.Empty<ushort>();   // Modifiers index * 2 + FC
    public ushort[] Acc = Array.Empty<ushort>();              // accuracy * 65535
    public float[] Pp = Array.Empty<float>();
    public ushort[] AccPp10 = Array.Empty<ushort>();          // acc pp * 10
    public ushort[] PassPp10 = Array.Empty<ushort>();         // pass pp * 10
    public int[] MapRank = Array.Empty<int>();
    public ushort[] Day = Array.Empty<ushort>();              // DayNumber

    // Computed from the others (ComputeDerived)
    public string[] Modes = Array.Empty<string>();
    public byte[] SpeedOfModifiers = Array.Empty<byte>();
    public ushort[] PlayerPosition = Array.Empty<ushort>();   // in the player's list (0 = their best)

    public int Speed(int i) => SpeedOfModifiers[ModifiersAndFc[i] >> 1];
    public string ModifiersOf(int i) => Modifiers[ModifiersAndFc[i] >> 1];
    public bool FC(int i) => (ModifiersAndFc[i] & 1) != 0;
    public float Stars(int i) => MapStars[Map[i] * 4 + Speed(i)];
    public float PredictedAcc(int i) => MapPredictedAcc[Map[i] * 4 + Speed(i)];
    public float Accuracy(int i) => Acc[i] / 65535f;
    public float AccPp(int i) => AccPp10[i] / 10f;
    public float PassPp(int i) => PassPp10[i] / 10f;
    public float TechPp(int i) => MathF.Max(0, Pp[i] - AccPp(i) - PassPp(i));
    public float Weight(int i) => PlayerPosition[i] < MaxWeighted ? Weights[PlayerPosition[i]] : 0;
    public DateTime Date(int i) => DayZero.AddDays(Day[i]);

    public static int DayNumber(DateTime utc) => (int)Math.Floor((utc - DayZero).TotalDays);

    private readonly ConcurrentDictionary<string, int[]> orders = new();

    // Score indexes sorted by a value, highest first. Kept under key.
    public int[] Order(string key, Func<int, float> value)
    {
        if (orders.TryGetValue(key, out var cached)) return cached;
        var keys = new float[Count];
        var order = new int[Count];
        for (int i = 0; i < Count; i++) { keys[i] = -value(i); order[i] = i; }
        Array.Sort(keys, order);
        if (orders.Count >= MaxSortOrders) orders.Clear();
        orders[key] = order;
        return order;
    }

    internal void ComputeDerived()
    {
        Modes = Maps.Select(m => m.Mode).Where(m => !string.IsNullOrEmpty(m)).Distinct().OrderBy(m => m).ToArray();
        SpeedOfModifiers = Modifiers.Select(m => (byte)(Pages.ScoreModifierFilter.SpeedModifier(m) switch { "SS" => 1, "FS" => 2, "SF" => 3, _ => 0 })).ToArray();
        var scoresSeen = new int[Players.Length];
        PlayerPosition = new ushort[Count];
        for (int i = 0; i < Count; i++) PlayerPosition[i] = (ushort)Math.Min(scoresSeen[Player[i]]++, ushort.MaxValue);
    }
}
