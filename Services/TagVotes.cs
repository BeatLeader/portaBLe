using Microsoft.Data.Sqlite;
using portaBLe.DB;

namespace portaBLe.Services;

// The visitors' votes for the maps' types (the Tags page). In their own file, not in the maps' databases: those are replaced by
// new ones, and a vote is on a map whichever database is shown. Must be kept when the website is deployed again:
// TagVotes:Path (or the environment variable TagVotes__Path) sets where it is.
public class TagVotes
{
    // Votes the same tag needs on a map to become its manual tag
    public const int VotesToTag = 2;

    private const string DefaultPath = "App_Data/tag-votes.db";

    private readonly string _connectionString;

    public TagVotes(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = Path.GetFullPath(configuration["TagVotes:Path"] ?? DefaultPath, environment.ContentRootPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        Execute("CREATE TABLE IF NOT EXISTS Votes (LeaderboardId TEXT NOT NULL, Voter TEXT NOT NULL, Tag TEXT NOT NULL, Timeset INTEGER NOT NULL, "
            + "PRIMARY KEY (LeaderboardId, Voter))");
    }

    // Votes of every map voted on: leaderboard id -> tag -> votes
    public Dictionary<string, Dictionary<string, int>> Counts() => ReadCounts("", null);

    public Dictionary<string, int> CountsOf(string leaderboardId) =>
        ReadCounts("WHERE LeaderboardId = $value", leaderboardId).GetValueOrDefault(leaderboardId) ?? new();

    // The tag these votes give a map, instead of its manual one: the most voted, from VotesToTag votes. Null when there's none, or
    // when tied.
    public static string? Winner(Dictionary<string, int> votes)
    {
        int most = votes.Values.DefaultIfEmpty().Max();
        return most >= VotesToTag && votes.Values.Count(v => v == most) == 1 ? votes.First(v => v.Value == most).Key : null;
    }

    // The maps whose votes give them a tag: leaderboard id -> tag
    public Dictionary<string, string> Winners() =>
        Counts().Select(m => (m.Key, Tag: Winner(m.Value))).Where(m => m.Tag != null).ToDictionary(m => m.Key, m => m.Tag!);

    // Puts the voted tag in a leaderboard read to be shown (not saved)
    public void ApplyTo(Leaderboard? leaderboard)
    {
        if (leaderboard != null) leaderboard.ManualMapType = Winner(CountsOf(leaderboard.Id)) ?? leaderboard.ManualMapType;
    }

    // A visitor's votes: leaderboard id -> tag
    public Dictionary<string, string> Of(string voter)
    {
        var votes = new Dictionary<string, string>();
        using var connection = Open();
        using var command = Command(connection, "SELECT LeaderboardId, Tag FROM Votes WHERE Voter = $voter", ("$voter", voter));
        using var reader = command.ExecuteReader();
        while (reader.Read()) votes[reader.GetString(0)] = reader.GetString(1);
        return votes;
    }

    // One vote per visitor and map: replaces their previous one. No tag: takes it back.
    public void Set(string leaderboardId, string voter, string? tag)
    {
        if (tag == null) Execute("DELETE FROM Votes WHERE LeaderboardId = $id AND Voter = $voter", ("$id", leaderboardId), ("$voter", voter));
        else Execute("INSERT INTO Votes VALUES ($id, $voter, $tag, $time) ON CONFLICT (LeaderboardId, Voter) DO UPDATE SET Tag = $tag, Timeset = $time",
            ("$id", leaderboardId), ("$voter", voter), ("$tag", tag), ("$time", DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
    }

    private Dictionary<string, Dictionary<string, int>> ReadCounts(string where, string? value)
    {
        var counts = new Dictionary<string, Dictionary<string, int>>();
        using var connection = Open();
        using var command = Command(connection, $"SELECT LeaderboardId, Tag, COUNT(*) FROM Votes {where} GROUP BY LeaderboardId, Tag");
        if (value != null) command.Parameters.AddWithValue("$value", value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!counts.TryGetValue(reader.GetString(0), out var tags)) counts[reader.GetString(0)] = tags = new();
            tags[reader.GetString(1)] = reader.GetInt32(2);
        }
        return counts;
    }

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = Open();
        using var command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
