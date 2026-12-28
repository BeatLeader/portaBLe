using Microsoft.AspNetCore.Mvc;
using portaBLe.Balance;
using portaBLe.DB;
using portaBLe.Refresh;
using portaBLe.Services;

namespace portaBLe.Pages;

// The balance goals' checks (Balance.BalanceGoals) of two databases, from what the goals command stored in them
public class BalanceGoalsModel : BasePageModel
{
    public List<DatabaseConfig> AllDatabases { get; set; } = new();
    public string Database1 { get; set; } = "";
    public string Database2 { get; set; } = "";
    public string Name1 { get; set; } = "";
    public string Name2 { get; set; } = "";
    public BalanceGoals.Report? Report1 { get; set; }
    public BalanceGoals.Report? Report2 { get; set; }

    public BalanceGoalsModel(DatabaseService dbService) : base(dbService) { }

    public async Task<IActionResult> OnGetAsync(string? db1 = null, string? db2 = null)
    {
        AllDatabases = _dbService.GetAvailableDatabases();
        Database1 = _dbService.Listed(db1) ?? AllDatabases.ElementAtOrDefault(0)?.FileName ?? "";
        Database2 = _dbService.Listed(db2) ?? AllDatabases.ElementAtOrDefault(1)?.FileName ?? Database1;
        Name1 = AllDatabases.FirstOrDefault(d => d.FileName == Database1)?.Name ?? Database1;
        Name2 = AllDatabases.FirstOrDefault(d => d.FileName == Database2)?.Name ?? Database2;
        Report1 = await Load(Database1);
        Report2 = await Load(Database2);
        return Page();
    }

    private async Task<BalanceGoals.Report?> Load(string database)
    {
        if (string.IsNullOrEmpty(database)) return null;
        using var context = GetDbContext(database);
        return await BalanceGoalsRefresh.Load(context);
    }
}
