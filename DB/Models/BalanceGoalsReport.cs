namespace portaBLe.DB;

// The Balance Goals page's report (Balance.BalanceGoals), as JSON: one row, written by BalanceGoalsRefresh
public class BalanceGoalsReport
{
    public int Id { get; set; }
    public string Json { get; set; } = "";
}
