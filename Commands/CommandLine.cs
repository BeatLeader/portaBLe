namespace portaBLe.Commands;

public record Command(string Name, string Arguments, string Description, Func<CommandArguments, Task> Run);

// Runs a command instead of the website: dotnet run -c Release -- <command> [arguments]
public static class CommandLine
{
    private static readonly (string Title, Command[] Commands)[] Sections =
    {
        ("Ratings", RatingCommands.All),
        ("Stored data", StoredDataCommands.All),
        ("Balance (read only)", BalanceCommands.All),
        ("Pp (read only)", PpCommands.All),
        ("Publishing", PublishCommands.All),
        ("Research (read only)", ResearchCommands.All),
    };

    // False when the arguments aren't for a command (the website's start with -)
    public static async Task<bool> TryRun(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith('-')) return false;
        var command = Sections.SelectMany(s => s.Commands).FirstOrDefault(c => c.Name == args[0]);
        if (command == null)
        {
            PrintHelp();
            return true;
        }

        CommandArguments arguments;
        try
        {
            arguments = new CommandArguments(args.Skip(1));
        }
        catch (Exception e) when (e is ArgumentException or FormatException)
        {
            Console.Error.WriteLine(e.Message);
            Environment.ExitCode = 1;
            return true;
        }
        await command.Run(arguments);
        return true;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("portaBLe <command> [arguments], or no command to start the website. [db]: a database file, wwwroot/Database.db by default.");
        foreach (var (title, commands) in Sections)
        {
            Console.WriteLine($"\n{title}");
            foreach (var command in commands)
            {
                Console.WriteLine($"  {command.Name} {command.Arguments}");
                Console.WriteLine($"      {command.Description}");
            }
        }
        Console.WriteLine($"\nAny command also takes settings to try: Group.Name=value (groups: {string.Join(", ", CommandSettings.GroupNames)})");
    }
}
