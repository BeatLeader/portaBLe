using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using portaBLe.Commands;
using portaBLe.DB;
using portaBLe.Services;
using System.Text.Json;

namespace portaBLe.Areas.Local.Pages;

// Runs the command line's commands from the browser. Only on this computer: LocalPages.
public class CommandsPageModel : PageModel
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly DatabaseService _databases;
    private readonly CommandRunner _runner;

    public CommandsPageModel(DatabaseService databases, CommandRunner runner)
    {
        _databases = databases;
        _runner = runner;
    }

    // Everything the page's script builds the form from
    public string CatalogJson => JsonSerializer.Serialize(new
    {
        sequences = CommandSequence.All.Select(s => new
        {
            s.Name,
            s.Description,
            commands = string.Join(", then ", s.Commands.Select(c => string.Join(' ', c))),
        }),
        sections = CommandLine.Sections.Select(s => new
        {
            s.Title,
            commands = s.Commands.Select(c => new
            {
                c.Name,
                c.Description,
                c.ChangesDatabase,
                c.Warning,
                arguments = c.Arguments.Select(a => new
                {
                    a.Name, type = a.Type.ToString(), a.Required, a.Many, a.Choices, a.Default, a.Description, a.Warning,
                }),
            }),
        }),
        settings = CommandSettings.All().Select(s => new { s.Name, s.Value }),
        databases = DatabaseFiles(),
        job = _runner.Job?.Id,
    }, JsonOptions);

    public void OnGet() { }

    public IActionResult OnGetDatabases() => new JsonResult(DatabaseFiles());

    // The lines a request would run, or what's wrong with it
    public IActionResult OnPostPreview([FromBody] CommandRequest request) =>
        Checked(request, steps => new { lines = steps.Select(s => s.Line) });

    public IActionResult OnPostRun([FromBody] CommandRequest request) => Checked(request, steps =>
    {
        var job = new CommandJob { Database = request.Target };
        return _runner.TryStart(job, steps) ? new { job = job.Id } : new { error = "A command is already running" };
    });

    public IActionResult OnPostStop(string id)
    {
        if (_runner.Job is { } job && job.Id == id) job.Stop();
        return new OkResult();
    }

    // The last job's state, and its output after the lines the page already has
    public IActionResult OnGetOutput(string id, int from)
    {
        if (_runner.Job is not { } job || job.Id != id) return NotFound();
        var state = job.State;   // before the output: once it's done, no line is missing
        return new JsonResult(new { state = state.ToString(), job.Seconds, job.Database, lines = job.OutputFrom(from) });
    }

    private IActionResult Checked(CommandRequest request, Func<List<JobStep>, object> answer)
    {
        try
        {
            return new JsonResult(answer(request.Steps(_databases)));
        }
        catch (RequestException e)
        {
            return new JsonResult(new { error = e.Message });
        }
    }

    // The default one first, then the last changed ones. Name: the website's, for the ones it lists.
    private IEnumerable<object> DatabaseFiles()
    {
        var listed = _databases.GetAvailableDatabases();
        return new DirectoryInfo(CommandArguments.WebRoot).GetFiles("*.db")
            .OrderByDescending(f => f.Name == Databases.DefaultFile).ThenByDescending(f => f.LastWriteTime)
            .Select(f => new
            {
                file = f.Name,
                name = listed.FirstOrDefault(d => d.FileName == f.Name)?.Name,
                changed = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                isDefault = f.Name == Databases.DefaultFile,
            });
    }
}
