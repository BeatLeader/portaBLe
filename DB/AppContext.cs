using Microsoft.EntityFrameworkCore;

namespace portaBLe;

// A portaBLe database: any of the .db files in wwwroot (open one with DB.Databases)
public class AppContext : DbContext
{
    public AppContext(DbContextOptions<AppContext> options) : base(options) { }

    public DbSet<DB.Player> Players { get; set; }
    public DbSet<DB.Score> Scores { get; set; }
    public DbSet<DB.Leaderboard> Leaderboards { get; set; }
    public DbSet<DB.ModifiersRating> ModifiersRating { get; set; }
    public DbSet<DB.Stats> Stats { get; set; }
    public DbSet<DB.LeaderboardBreakdown> LeaderboardBreakdowns { get; set; }
    public DbSet<DB.BalanceGoalsReport> BalanceGoalsReports { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => DB.CurveModelConfig.Apply(modelBuilder);
}
