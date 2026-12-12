using System.ComponentModel.DataAnnotations;

namespace portaBLe.DB;

public class Score
{
    public int Id { get; set; }

    public int Timepost { get; set; }
    public float Pp { get; set; }
    public float AccPP { get; set; }
    public float TechPP { get; set; }
    public float PassPP { get; set; }
    public float BonusPp { get; set; }
    public float Weight { get; set; }
    [StringLength(25, MinimumLength = 0)]
    public string PlayerId { get; set; }
    public int Rank { get; set; }
    public Player Player { get; set; }
    [StringLength(25, MinimumLength = 0)]
    public string LeaderboardId { get; set; }
    public Leaderboard Leaderboard { get; set; }
    public float Accuracy { get; set; }
    public string Modifiers { get; set; }
    public bool FC { get; set; }
    public float FCAcc { get; set; }
}
