using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace portaBLe.DB;

// Per-leaderboard acc curves are stored as text, "x,y;x,y;...".
// Applied in OnModelCreating of every context that maps Leaderboard / ModifiersRating.
public static class CurveModelConfig
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        var converter = new ValueConverter<List<Vector2>, string>(
            v => Leaderboard.SerializeCurve(v),
            v => Leaderboard.ParseCurve(v));
        var comparer = new ValueComparer<List<Vector2>>(
            (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
            v => v.Aggregate(0, (h, p) => HashCode.Combine(h, p)),
            v => v.ToList());

        void Map<T>(System.Linq.Expressions.Expression<Func<T, List<Vector2>>> property) where T : class =>
            modelBuilder.Entity<T>().Property(property).HasConversion(converter, comparer);

        Map<Leaderboard>(l => l.Curve);
        Map<ModifiersRating>(m => m.SSCurve);
        Map<ModifiersRating>(m => m.FSCurve);
        Map<ModifiersRating>(m => m.SFCurve);
    }
}
