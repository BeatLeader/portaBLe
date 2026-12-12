using System.ComponentModel.DataAnnotations;

namespace portaBLe.DB;

public class Player
{
    [StringLength(25, MinimumLength = 0)]
    public string Id { get; set; }
    public float Pp { get; set; }
    public float AccPp { get; set; }
    public float TechPp { get; set; }
    public float PassPp { get; set; }
    public int Rank { get; set; }
    [StringLength(50, MinimumLength = 0)]
    public string Name { get; set; }
    [StringLength(5, MinimumLength = 0)]
    public string Country { get; set; }
    public int CountryRank { get; set; }
    [StringLength(100, MinimumLength = 0)]
    public string Avatar { get; set; }

    public float TopPp { get; set; }
    public int RankedPlayCount { get; set; }
    // The Ranking page's style tags (PlayerStyles.Encode), stored by PlayerStyles.StoreAsync
    [StringLength(40, MinimumLength = 0)]
    public string? Style { get; set; }
}
