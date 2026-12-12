using portaBLe.DB;
using RatingAPI.Ratings;

namespace portaBLe.Services;

// RatingBreakdown (speed, tech and acc over time) as stored in LeaderboardBreakdowns: a byte per value, 255 = the series' max
public static class MapBreakdown
{
    public static LeaderboardBreakdown Encode(string id, RatingBreakdown breakdown)
    {
        var (speedMax, speed) = ToBytes(breakdown.Speed);
        var (techMax, tech) = ToBytes(breakdown.Tech);
        var (accMax, acc) = ToBytes(breakdown.Acc);
        return new LeaderboardBreakdown
        {
            Id = id, Start = (float)breakdown.Start,
            SpeedMax = speedMax, TechMax = techMax, AccMax = accMax,
            Speed = speed, Tech = tech, Acc = acc,
        };
    }

    public static RatingBreakdown Decode(LeaderboardBreakdown stored) => new()
    {
        Start = stored.Start,
        Speed = FromBytes(stored.Speed, stored.SpeedMax),
        Tech = FromBytes(stored.Tech, stored.TechMax),
        Acc = FromBytes(stored.Acc, stored.AccMax),
    };

    private static (float Max, byte[] Bytes) ToBytes(double[] values)
    {
        double max = values.Length > 0 ? values.Max() : 0;
        var bytes = values.Select(v => max > 0 ? (byte)Math.Round(Math.Clamp(v / max, 0, 1) * 255) : (byte)0).ToArray();
        return ((float)max, bytes);
    }

    private static double[] FromBytes(byte[] bytes, float max) => bytes.Select(b => b / 255.0 * max).ToArray();
}
