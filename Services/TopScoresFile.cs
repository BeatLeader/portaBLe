using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace portaBLe.Services;

// The file of a TopScoresSnapshot: a header, then its columns gzipped (about 56 MB for 4.4 million scores)
public static class TopScoresFile
{
    private const string Magic = "TOPSCORES";
    private const int FormatVersion = 2;

    // The content stamp a cache file was built for (null: no file, or another format)
    public static string? StampOf(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var file = File.OpenRead(path);
            using var header = new BinaryReader(file, Encoding.UTF8);
            if (header.ReadString() != Magic || header.ReadInt32() != FormatVersion) return null;
            return header.ReadString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteColumn<T>(Stream stream, T[] column) where T : struct =>
        stream.Write(MemoryMarshal.AsBytes(column.AsSpan()));

    private static T[] ReadColumn<T>(Stream stream, int count) where T : struct
    {
        var column = new T[count];
        stream.ReadExactly(MemoryMarshal.AsBytes(column.AsSpan()));
        return column;
    }

    public static void Write(string path, TopScoresSnapshot s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        using (var file = File.Create(temp))
        {
            using (var header = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true))
            {
                header.Write(Magic);
                header.Write(FormatVersion);
                header.Write(s.ContentStamp);
                header.Write(s.BuiltAtUtc.Ticks);
                header.Write(s.BuildSeconds);
                header.Write(s.Count);
            }
            using var gzip = new GZipStream(file, CompressionLevel.Optimal);
            using var buffered = new BufferedStream(gzip, 1 << 16);
            using (var w = new BinaryWriter(buffered, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(s.Players.Length);
                foreach (var p in s.Players) { w.Write(p.Id); w.Write(p.Name); w.Write(p.Rank); }
                w.Write(s.Maps.Length);
                foreach (var m in s.Maps) { w.Write(m.Id); w.Write(m.Name); w.Write(m.Mapper); w.Write(m.Difficulty); w.Write(m.Mode); }
                w.Write(s.Modifiers.Length);
                foreach (var m in s.Modifiers) w.Write(m);
            }
            WriteColumn(buffered, s.MapStars);
            WriteColumn(buffered, s.MapPredictedAcc);
            WriteColumn(buffered, s.Player);
            WriteColumn(buffered, s.Map);
            WriteColumn(buffered, s.ModifiersAndFc);
            WriteColumn(buffered, s.Acc);
            // pp as drops in hundredths from the previous score (sorted, so mostly 0 or tiny: compresses to almost nothing)
            var drops = new int[s.Count];
            long previous = 0;
            for (int i = 0; i < s.Count; i++)
            {
                long hundredths = (long)Math.Round(s.Pp[i] * 100.0);
                drops[i] = (int)(i == 0 ? hundredths : previous - hundredths);
                previous = hundredths;
            }
            WriteColumn(buffered, drops);
            WriteColumn(buffered, s.AccPp10);
            WriteColumn(buffered, s.PassPp10);
            WriteColumn(buffered, s.MapRank);
            WriteColumn(buffered, s.Day);
        }
        File.Move(temp, path, true);
    }

    // null when the file is missing, unreadable, an older format or made from another version of the database
    public static TopScoresSnapshot? TryRead(string path, string contentStamp)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var watch = Stopwatch.StartNew();
            using var file = File.OpenRead(path);
            var s = new TopScoresSnapshot();
            using (var header = new BinaryReader(file, Encoding.UTF8, leaveOpen: true))
            {
                if (header.ReadString() != Magic || header.ReadInt32() != FormatVersion) return null;
                s.ContentStamp = header.ReadString();
                if (s.ContentStamp != contentStamp)
                {
                    Console.WriteLine($"Top scores cache: {Path.GetFileName(path)} is for another version of the database");
                    return null;
                }
                s.BuiltAtUtc = new DateTime(header.ReadInt64(), DateTimeKind.Utc);
                s.BuildSeconds = header.ReadDouble();
                s.Count = header.ReadInt32();
            }
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var buffered = new BufferedStream(gzip, 1 << 16);
            using (var r = new BinaryReader(buffered, Encoding.UTF8, leaveOpen: true))
            {
                s.Players = new TopScoresSnapshot.PlayerInfo[r.ReadInt32()];
                for (int i = 0; i < s.Players.Length; i++) s.Players[i] = new TopScoresSnapshot.PlayerInfo(r.ReadString(), r.ReadString(), r.ReadInt32());
                s.Maps = new TopScoresSnapshot.MapInfo[r.ReadInt32()];
                for (int i = 0; i < s.Maps.Length; i++) s.Maps[i] = new TopScoresSnapshot.MapInfo(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString());
                s.Modifiers = new string[r.ReadInt32()];
                for (int i = 0; i < s.Modifiers.Length; i++) s.Modifiers[i] = r.ReadString();
            }
            int n = s.Count;
            s.MapStars = ReadColumn<float>(buffered, s.Maps.Length * 4);
            s.MapPredictedAcc = ReadColumn<float>(buffered, s.Maps.Length * 4);
            s.Player = ReadColumn<int>(buffered, n);
            s.Map = ReadColumn<ushort>(buffered, n);
            s.ModifiersAndFc = ReadColumn<ushort>(buffered, n);
            s.Acc = ReadColumn<ushort>(buffered, n);
            var drops = ReadColumn<int>(buffered, n);
            s.Pp = new float[n];
            long hundredths = 0;
            for (int i = 0; i < n; i++)
            {
                hundredths = i == 0 ? drops[i] : hundredths - drops[i];
                s.Pp[i] = hundredths / 100f;
            }
            drops = null!;
            s.AccPp10 = ReadColumn<ushort>(buffered, n);
            s.PassPp10 = ReadColumn<ushort>(buffered, n);
            s.MapRank = ReadColumn<int>(buffered, n);
            s.Day = ReadColumn<ushort>(buffered, n);
            s.ComputeDerived();
            Console.WriteLine($"Top scores cache: loaded {Path.GetFileName(path)} ({n:N0} scores) in {watch.Elapsed.TotalSeconds:F1} s");
            return s;
        }
        catch (Exception e)
        {
            Console.WriteLine($"Top scores cache: could not read {path}, rebuilding: {e.Message}");
            return null;
        }
    }
}
