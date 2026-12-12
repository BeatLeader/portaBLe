using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;

namespace portaBLe.Services;

// Reads a TopScoresSnapshot from a database, with plain SQL to keep 4.4 million scores under a minute
public static class TopScoresReader
{
    private static async Task<DbConnection> OpenAsync(DbContext context)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        return connection;
    }

    private static DbCommand Command(DbConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        return command;
    }

    // Changes whenever a refresh changes ratings, scores or players; the same for the same database copied elsewhere
    public static async Task<string> ContentStampAsync(DbContext context)
    {
        var connection = await OpenAsync(context);
        var parts = new List<string>();
        foreach (var sql in new[]
        {
            "SELECT COUNT(*), TOTAL(Pp), TOTAL(Rank), TOTAL(AccPp) FROM Players",
            "SELECT COUNT(*), TOTAL(Stars), TOTAL(PredictedAcc), TOTAL(AccRating), TOTAL(PassRating) FROM Leaderboards",
            "SELECT MAX(Id) FROM Scores",
        })
        {
            using var command = Command(connection, sql);
            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                for (int i = 0; i < reader.FieldCount; i++)
                    parts.Add(reader.IsDBNull(i) ? "-" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? "");
        }
        return string.Join("|", parts);
    }

    public static async Task<TopScoresSnapshot> ReadAsync(DbContext context, string dbPath)
    {
        var watch = Stopwatch.StartNew();
        Console.WriteLine($"Top scores cache: building for {Path.GetFileName(dbPath)}");
        var connection = await OpenAsync(context);
        static string Text(DbDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        static float Number(DbDataReader r, int i) => r.IsDBNull(i) ? 0f : (float)r.GetDouble(i);

        var players = new List<TopScoresSnapshot.PlayerInfo>();
        var playerIndex = new Dictionary<string, int>();
        using (var command = Command(connection, "SELECT Id, Name, Rank FROM Players"))
        using (var r = await command.ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                string id = Text(r, 0);
                playerIndex[id] = players.Count;
                players.Add(new TopScoresSnapshot.PlayerInfo(id, Text(r, 1), r.IsDBNull(2) ? 0 : r.GetInt32(2)));
            }

        var maps = new List<TopScoresSnapshot.MapInfo>();
        var mapIndex = new Dictionary<string, int>();
        var stars = new List<float>();
        var predicted = new List<float>();
        using (var command = Command(connection,
            "SELECT l.Id, l.Name, l.Mapper, l.DifficultyName, l.ModeName, l.Stars, l.PredictedAcc, " +
            "m.SSStars, m.FSStars, m.SFStars, m.SSPredictedAcc, m.FSPredictedAcc, m.SFPredictedAcc " +
            "FROM Leaderboards l LEFT JOIN ModifiersRating m ON m.Id = l.ModifiersRatingId"))
        using (var r = await command.ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                string id = Text(r, 0);
                mapIndex[id] = maps.Count;
                maps.Add(new TopScoresSnapshot.MapInfo(id, Text(r, 1), Text(r, 2), Text(r, 3), Text(r, 4)));
                float baseStars = Number(r, 5), basePredicted = Number(r, 6);
                // A speed modifier that isn't rated uses the base values (as ScoreModifierFilter.Pick)
                stars.Add(baseStars);
                for (int k = 7; k <= 9; k++) { float v = Number(r, k); stars.Add(v > 0 ? v : baseStars); }
                predicted.Add(basePredicted);
                for (int k = 10; k <= 12; k++) { float v = Number(r, k); predicted.Add(v > 0 ? v : basePredicted); }
            }
        if (maps.Count > ushort.MaxValue) throw new InvalidOperationException($"{maps.Count} leaderboards: more than the cache format holds");

        int capacity;
        using (var command = Command(connection, "SELECT COUNT(*) FROM Scores WHERE Pp > 0"))
            capacity = Convert.ToInt32(await command.ExecuteScalarAsync());

        var ids = new int[capacity];
        var player = new int[capacity];
        var map = new ushort[capacity];
        var modifiersAndFc = new ushort[capacity];
        var acc = new ushort[capacity];
        var pp = new float[capacity];
        var accPp = new ushort[capacity];
        var passPp = new ushort[capacity];
        var rank = new int[capacity];
        var day = new ushort[capacity];
        var modifiers = new List<string>();
        var modifierIndex = new Dictionary<string, int>();
        static ushort ToUshort(double v) => (ushort)Math.Clamp(Math.Round(v), 0, ushort.MaxValue);

        int n = 0;
        using (var command = Command(connection,
            "SELECT Id, PlayerId, LeaderboardId, Modifiers, Accuracy, Pp, AccPP, PassPP, Rank, FC, Timepost FROM Scores WHERE Pp > 0"))
        using (var r = await command.ExecuteReaderAsync())
            while (await r.ReadAsync())
            {
                if (n >= capacity) break;
                if (r.IsDBNull(1) || r.IsDBNull(2)) continue;
                if (!playerIndex.TryGetValue(r.GetString(1), out int p) || !mapIndex.TryGetValue(r.GetString(2), out int m)) continue;
                string mods = Text(r, 3);
                if (!modifierIndex.TryGetValue(mods, out int mi))
                {
                    mi = modifiers.Count;
                    modifiers.Add(mods);
                    modifierIndex[mods] = mi;
                }
                bool fc = !r.IsDBNull(9) && r.GetInt64(9) != 0;
                long timepost = r.IsDBNull(10) ? 0 : r.GetInt64(10);

                ids[n] = r.GetInt32(0);
                player[n] = p;
                map[n] = (ushort)m;
                modifiersAndFc[n] = (ushort)(mi * 2 + (fc ? 1 : 0));
                acc[n] = ToUshort(Number(r, 4) * 65535.0);
                pp[n] = Number(r, 5);
                accPp[n] = ToUshort(Number(r, 6) * 10.0);
                passPp[n] = ToUshort(Number(r, 7) * 10.0);
                rank[n] = r.IsDBNull(8) ? 0 : r.GetInt32(8);
                day[n] = timepost > 0 ? ToUshort(TopScoresSnapshot.DayNumber(DateTimeOffset.FromUnixTimeSeconds(timepost).UtcDateTime)) : (ushort)0;
                n++;
            }
        if (modifiers.Count > ushort.MaxValue / 2) throw new InvalidOperationException("Too many modifier combinations for the cache format");

        // Best pp first, ties by score id (the order ScoresPlayersRefresh gives the weights in)
        var keys = new long[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            keys[i] = ((long)(int.MaxValue - BitConverter.SingleToInt32Bits(pp[i])) << 32) | (uint)ids[i];
            order[i] = i;
        }
        Array.Sort(keys, order);
        keys = null!;
        ids = null!;
        T[] Sorted<T>(T[] column) { var result = new T[n]; for (int i = 0; i < n; i++) result[i] = column[order[i]]; return result; }

        var snapshot = new TopScoresSnapshot
        {
            DbPath = dbPath,
            BuiltAtUtc = DateTime.UtcNow,
            Players = players.ToArray(),
            Maps = maps.ToArray(),
            Modifiers = modifiers.ToArray(),
            MapStars = stars.ToArray(),
            MapPredictedAcc = predicted.ToArray(),
            Count = n,
        };
        snapshot.Player = Sorted(player); player = null!;
        snapshot.Map = Sorted(map); map = null!;
        snapshot.ModifiersAndFc = Sorted(modifiersAndFc); modifiersAndFc = null!;
        snapshot.Acc = Sorted(acc); acc = null!;
        // pp to 0.01, as stored in the file
        var sortedPp = Sorted(pp); pp = null!;
        for (int i = 0; i < n; i++) sortedPp[i] = MathF.Round(sortedPp[i] * 100) / 100;
        snapshot.Pp = sortedPp;
        snapshot.AccPp10 = Sorted(accPp); accPp = null!;
        snapshot.PassPp10 = Sorted(passPp); passPp = null!;
        snapshot.MapRank = Sorted(rank); rank = null!;
        snapshot.Day = Sorted(day);

        watch.Stop();
        snapshot.BuildSeconds = watch.Elapsed.TotalSeconds;
        Console.WriteLine($"Top scores cache: {n:N0} scores in {snapshot.BuildSeconds:F1} s");
        return snapshot;
    }
}
