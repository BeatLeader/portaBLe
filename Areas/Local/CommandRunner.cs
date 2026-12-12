using Microsoft.Data.Sqlite;
using portaBLe.Commands;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace portaBLe.Areas.Local;

// One thing a job does: a command, or work of the website itself (copying a database...). Line: how it's shown in the output.
public record JobStep(string Line, Func<CommandJob, CancellationToken, Task> Run);

public enum JobState { Running, Done, Failed, Stopped }

// Steps run one after the other, until one fails
public class CommandJob
{
    private readonly List<string> _output = new();
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly CancellationTokenSource _stop = new();

    public string Id { get; } = Guid.NewGuid().ToString("N");
    // The database it's about, if any
    public string? Database { get; init; }
    public JobState State { get; private set; } = JobState.Running;
    public double Seconds => _time.Elapsed.TotalSeconds;

    public void Write(string line)
    {
        lock (_output) _output.Add(line);
    }

    public string[] OutputFrom(int line)
    {
        lock (_output) return _output.Skip(line).ToArray();
    }

    public void Stop() => _stop.Cancel();

    public async Task Run(IEnumerable<JobStep> steps)
    {
        var state = JobState.Done;
        try
        {
            foreach (var step in steps)
            {
                _stop.Token.ThrowIfCancellationRequested();
                Write($"> {step.Line}");
                await step.Run(this, _stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
            Write("Stopped");
            state = JobState.Stopped;
        }
        catch (Exception e)
        {
            Write(e.Message);
            state = JobState.Failed;
        }
        _time.Stop();
        State = state;
    }
}

// Runs a job at a time. Each command is its own process, as from the command line: its settings are global values, which would
// change the website's pp too.
public class CommandRunner
{
    private readonly object _lock = new();

    // The last one, running or not
    public CommandJob? Job { get; private set; }

    // False when one is already running
    public bool TryStart(CommandJob job, IEnumerable<JobStep> steps)
    {
        lock (_lock)
        {
            if (Job?.State == JobState.Running) return false;
            Job = job;
        }
        _ = Task.Run(() => job.Run(steps));
        return true;
    }

    public static async Task RunCommand(IEnumerable<string> arguments, CommandJob job, CancellationToken stop)
    {
        // The website's idle connections keep the files open: `import` couldn't rename the database
        SqliteConnection.ClearAllPools();

        var program = Environment.ProcessPath!;
        var start = new ProcessStartInfo(program)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment[CommandLine.WebsiteProcessVariable] = Environment.ProcessId.ToString();
        // Started as `dotnet portaBLe.dll`
        if (Path.GetFileNameWithoutExtension(program) == "dotnet") start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => { if (e.Data != null) job.Write(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) job.Write(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        if (process.ExitCode != 0) throw new InvalidOperationException($"The command failed (exit code {process.ExitCode})");
    }
}
