using Microsoft.AspNetCore.Mvc.RazorPages;
using portaBLe.DB;
using portaBLe.Services;

namespace portaBLe.Pages;

// A page about one database, chosen with ?db=
public class BasePageModel : PageModel
{
    protected readonly DatabaseService _dbService;

    public List<DatabaseConfig> AvailableDatabases { get; set; } = new();
    public string SelectedDatabase { get; set; } = "";

    public BasePageModel(DatabaseService dbService)
    {
        _dbService = dbService;
    }

    // No database asked for, or one that isn't listed or present anymore (an old link): the main database
    protected void SelectDatabase(string? requested)
    {
        AvailableDatabases = _dbService.GetAvailableDatabases();
        SelectedDatabase = _dbService.ResolveDatabaseFileName(requested);
    }

    protected AppContext GetDbContext() => _dbService.CreateContext(SelectedDatabase);

    protected AppContext GetDbContext(string dbFileName) => _dbService.CreateContext(dbFileName);
}
