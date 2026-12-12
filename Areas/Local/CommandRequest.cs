using Microsoft.Data.Sqlite;
using portaBLe.Commands;
using portaBLe.DB;
using portaBLe.Services;
using System.Globalization;
using System.Text.RegularExpressions;

namespace portaBLe.Areas.Local;

// A problem with what was filled in, shown on the page
public class RequestException : Exception
{
    public RequestException(string message) : base(message) { }
}

// Commands to run one after the other after a change
public record CommandSequence(string Name, string Description, string[][] Commands)
{
    public static readonly CommandSequence[] All =
    {
        new("Analyzer or Acc AI", "Rates every map again, runs the acc reweighter and rescores", new[] { new[] { "rerate" }, new[] { "accreweight", "rescore" } }),
        new("Acc rating", "Computes the acc ratings again, runs the acc reweighter and rescores", new[] { new[] { "reacc" }, new[] { "accreweight", "rescore" } }),
        new("Acc curves", "Builds the acc curves again and rescores", new[] { new[] { "recurve" } }),
        new("pp formula", "Updates stars, scores, players and leaderboards", new[] { new[] { "rescore" } }),
    };
}

// What was filled in on the Commands page, and the steps it makes. Files are names in wwwroot.
public class CommandRequest
{
    // One of them
    public string? Command { get; set; }
    public string? Sequence { get; set; }

    public string? Database { get; set; }
    // Copies the database to this file first, and runs on the copy
    public string? CopyTo { get; set; }
    // Adds the database to databases.json with this name once done
    public string? ListAs { get; set; }
    // The other arguments, by name. Flags: "true".
    public Dictionary<string, string> Values { get; set; } = new();
    // Group.Name=value
    public List<string> Settings { get; set; } = new();

    // The file the commands run on
    public string? Target => string.IsNullOrWhiteSpace(CopyTo) ? Database : CopyTo.Trim();

    public List<JobStep> Steps(DatabaseService databases)
    {
        var steps = new List<JobStep>();
        var settings = Settings.Where(s => !string.IsNullOrWhiteSpace(s)).Select(CheckedSetting).ToList();
        var commands = Commands(databases);
        bool hasDatabase = commands.Any(c => c.HasDatabase);

        if (hasDatabase)
        {
            CheckDatabase(databases, Database);
            if (Target != Database) steps.Add(Copy(databases));
        }
        foreach (var (arguments, _) in commands)
        {
            var all = arguments.Concat(settings).ToList();
            var line = string.Join(' ', all.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
            steps.Add(new JobStep($"dotnet run -c Release -- {line}", (job, stop) => CommandRunner.RunCommand(all, job, stop)));
        }
        if (hasDatabase && !string.IsNullOrWhiteSpace(ListAs)) steps.Add(AddToList(databases, commands.Select(c => c.Arguments[0]).Concat(settings)));
        return steps;
    }

    private List<(List<string> Arguments, bool HasDatabase)> Commands(DatabaseService databases)
    {
        if (Sequence != null)
        {
            var sequence = CommandSequence.All.FirstOrDefault(s => s.Name == Sequence) ?? throw new RequestException($"No sequence {Sequence}");
            return sequence.Commands.Select(c => (c.Take(1).Append($"wwwroot/{Target}").Concat(c.Skip(1)).ToList(), true)).ToList();
        }
        var command = CommandLine.Sections.SelectMany(s => s.Commands).FirstOrDefault(c => c.Name == Command) ?? throw new RequestException($"No command {Command}");
        return new() { (Arguments(command, databases), command.Arguments.Any(a => a.Type == ArgumentType.Database)) };
    }

    private List<string> Arguments(Command command, DatabaseService databases)
    {
        var arguments = new List<string> { command.Name };
        // Values are told apart by their order: one left empty needs its default when a later one is filled in
        var skipped = new List<Argument>();
        bool databaseGiven = false;
        foreach (var argument in command.Arguments)
        {
            var value = Values.GetValueOrDefault(argument.Name)?.Trim() ?? "";
            if (argument.Type == ArgumentType.Database)
            {
                if (databaseGiven) CheckDatabase(databases, value);
                arguments.Add($"wwwroot/{(databaseGiven ? value : Target)}");
                databaseGiven = true;
            }
            else if (argument.Type == ArgumentType.Flag)
            {
                if (value == "true") arguments.Add(argument.Name);
            }
            else if (value == "")
            {
                if (argument.Required) throw new RequestException($"Fill in {argument.Name}");
                if (argument.Type == ArgumentType.Value && !argument.Many) skipped.Add(argument);
            }
            else if (argument.Type == ArgumentType.Choice)
            {
                arguments.Add(argument.Choices.Contains(value) ? value : throw new RequestException($"{argument.Name}: {string.Join(", ", argument.Choices)}"));
            }
            else
            {
                if (value.Contains(',')) throw new RequestException($"{argument.Name}: decimals are written with a dot, and values are separated by spaces");
                if (value.Contains('=') || value.EndsWith(".db", StringComparison.OrdinalIgnoreCase)) throw new RequestException($"{argument.Name} can't be {value}");
                if (argument.Name == "out.csv" && !value.EndsWith(".csv")) throw new RequestException("The file's name must end with .csv");
                arguments.AddRange(skipped.Select(s => s.Default ?? throw new RequestException($"Fill in {s.Name} too")));
                skipped.Clear();
                if (argument.Many) arguments.AddRange(value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                else arguments.Add(value);
            }
        }
        return arguments;
    }

    private static string CheckedSetting(string setting)
    {
        var parts = setting.Split('=', 2, StringSplitOptions.TrimEntries);
        var (name, value) = (parts[0], parts.ElementAtOrDefault(1) ?? "");
        var known = CommandSettings.All().FirstOrDefault(s => s.Name == name);
        if (known.Name == null) throw new RequestException($"No setting {name}");
        bool valid = name == "Parity" ? value is "ml" or "dp"
            : known.Value is "True" or "False" ? bool.TryParse(value, out _)
            : int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
                || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        return valid ? $"{name}={value}" : throw new RequestException($"{name} can't be \"{value}\" (it's {known.Value} in the code)");
    }

    private static void CheckDatabase(DatabaseService databases, string? file)
    {
        if (string.IsNullOrEmpty(file) || Path.GetFileName(file) != file || !file.EndsWith(".db") || !File.Exists(databases.PathOf(file)))
        {
            throw new RequestException($"No database {file}");
        }
    }

    private JobStep Copy(DatabaseService databases)
    {
        var (from, to) = (databases.PathOf(Database!), databases.PathOf(Target!));
        if (!Regex.IsMatch(Target!, @"^[A-Za-z0-9_][A-Za-z0-9_.-]*\.db$")) throw new RequestException("The copy's name: letters, digits, - _ and . only, ending with .db");
        if (File.Exists(to)) throw new RequestException($"{Target} already exists");

        // Through SQLite rather than as a file: it also has what's still in the write-ahead log
        return new JobStep($"cp wwwroot/{Database} wwwroot/{Target}", (_, _) => Task.Run(() =>
        {
            try
            {
                using var source = new SqliteConnection($"Data Source={from};Mode=ReadOnly;Pooling=False;");
                using var copy = new SqliteConnection($"Data Source={to};Pooling=False;");
                source.Open();
                copy.Open();
                source.BackupDatabase(copy);
            }
            catch
            {
                File.Delete(to);
                throw;
            }
        }));
    }

    private JobStep AddToList(DatabaseService databases, IEnumerable<string> ranWith)
    {
        var file = Target!;
        if (databases.GetAvailableDatabases().Any(d => d.FileName == file)) throw new RequestException($"{file} is already on the website");
        var config = new DatabaseConfig { Name = ListAs!.Trim(), FileName = file, Description = $"{Database}: {string.Join(", ", ranWith)}" };
        return new JobStep($"Adding {file} to databases.json as {config.Name}", (_, _) =>
        {
            databases.Add(config);
            return Task.CompletedTask;
        });
    }
}
