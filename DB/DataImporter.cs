using Microsoft.EntityFrameworkCore;
using portaBLe.Refresh;
using ProtoBuf;
using System.IO.Compression;

namespace portaBLe.DB;

// Fills a new database from BeatLeader's dump: a zip with one protobuf BigExportResponse
public static class DataImporter
{
    public static async Task Import(string dumpPath, AppContext dbContext)
    {
        var dump = Read(dumpPath);
        // A failed import is started over: no journal or sync to disk needed. They're settings of the open connection.
        await dbContext.Database.OpenConnectionAsync();
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=OFF; PRAGMA synchronous=OFF;");

        var leaderboards = dump.Maps.Select(ToLeaderboard).ToList();
        var modifiers = leaderboards.Select(lb => lb.ModifiersRating).OfType<ModifiersRating>().ToList();
        for (int i = 0; i < modifiers.Count; i++) modifiers[i].Id = i + 1;
        var players = dump.Players.Select(p => new Player { Id = p.Id, Name = p.Name, Country = p.Country, Avatar = p.Avatar }).ToList();
        var scores = dump.Scores.Select(s => new Score
        {
            Id = s.Id,
            PlayerId = s.PlayerId,
            LeaderboardId = s.LeaderboardId,
            Timepost = s.Timepost,
            Accuracy = s.Accuracy,
            Modifiers = s.Modifiers,
            FC = s.FC,
            FCAcc = s.FCAcc,
        }).ToList();

        await dbContext.BulkInsertAsync(modifiers);
        await dbContext.BulkInsertAsync(leaderboards, ("ModifiersRatingId", lb => lb.ModifiersRating?.Id));
        await dbContext.BulkInsertAsync(players);
        await dbContext.BulkInsertAsync(scores);
        await dbContext.Database.CloseConnectionAsync();
        Console.WriteLine($"Imported {leaderboards.Count} leaderboards, {players.Count} players and {scores.Count} scores");
    }

    private static BigExportResponse Read(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        using var content = archive.Entries[0].Open();
        return Serializer.Deserialize<BigExportResponse>(content);
    }

    private static Leaderboard ToLeaderboard(ExportMap map)
    {
        var leaderboard = new Leaderboard
        {
            Id = map.Id,
            Name = map.Name,
            Hash = map.Hash,
            SongId = map.SongId,
            ModeName = map.ModeName,
            DifficultyName = map.DifficultyName,
            Cover = map.CoverImage,
            Mapper = map.Mapper,
            PassRating = map.PassRating ?? 0,
            AccRating = map.AccRating ?? 0,
            TechRating = map.TechRating ?? 0,
            PredictedAcc = map.PredictedAcc ?? 0,
            BombAvoidances = map.BombAvoidances ?? 0,
            LinearPercent = map.LinearPercent ?? 0,
            MultiPercentage = map.MultiPercentage ?? 0,
            ParityErrors = map.ParityErrors ?? 0,
            ModifiersRating = map.ModifiersRating?.ToDBModel(),
        };
        leaderboard.Stars = RatingMath.StarsOf(leaderboard);
        return leaderboard;
    }
}
