using System.Diagnostics;
using System.Text;

namespace portaBLe.Commands;

// Runs a command instead of the website: dotnet run -c Release -- <command> [arguments]
public static class CommandLine
{
    public static readonly (string Title, Command[] Commands)[] Sections =
    {
        ("Ratings", RatingCommands.All),
        ("Stored data", StoredDataCommands.All),
        ("Balance (read only)", BalanceCommands.All),
        ("Pp (read only)", PpCommands.All),
        ("Publishing", PublishCommands.All),
        ("Research (read only)", ResearchCommands.All),
    };

    // Set by the website's Commands page to its process id, when it runs a command
    public const string WebsiteProcessVariable = "PORTABLE_WEBSITE_PROCESS";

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

        if (Environment.GetEnvironmentVariable(WebsiteProcessVariable) is string website) RunForWebsite(int.Parse(website));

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

    // The output in UTF-8, as the website reads it. Stops with the website, or it would go on unseen.
    private static void RunForWebsite(int processId)
    {
        static TextWriter Utf8(Stream stream) => TextWriter.Synchronized(new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true });
        Console.SetOut(Utf8(Console.OpenStandardOutput()));
        Console.SetError(Utf8(Console.OpenStandardError()));
        // Its own thread: rating maps keeps the thread pool's busy
        new Thread(() =>
        {
            try
            {
                using var website = Process.GetProcessById(processId);
                website.WaitForExit();
            }
            catch (ArgumentException) { }   // already closed
            Environment.Exit(1);
        }) { IsBackground = true }.Start();
    }

    private static void PrintHelp()
    {
        Console.WriteLine("portaBLe <command> [arguments], or no command to start the website. [db]: a database file, wwwroot/Database.db by default.");
        foreach (var (title, commands) in Sections)
        {
            Console.WriteLine($"\n{title}");
            foreach (var command in commands)
            {
                Console.WriteLine($"  {command.Name} {command.Usage}");
                Console.WriteLine($"      {command.Description}");
            }
        }
        Console.WriteLine($"\nAny command also takes settings to try: Group.Name=value (groups: {string.Join(", ", CommandSettings.GroupNames)})");
    }
}
