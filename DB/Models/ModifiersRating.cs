using System.Numerics;

namespace portaBLe.DB;

public class ModifiersRating
{
    public int Id { get; set; }
    public float FSPredictedAcc { get; set; }
    public float FSPassRating { get; set; }
    public float FSAccRating { get; set; }
    public float FSTechRating { get; set; }
    public float FSStars { get; set; }

    public float SSPredictedAcc { get; set; }
    public float SSPassRating { get; set; }
    public float SSAccRating { get; set; }
    public float SSTechRating { get; set; }
    public float SSStars { get; set; }

    public float SFPredictedAcc { get; set; }
    public float SFPassRating { get; set; }
    public float SFAccRating { get; set; }
    public float SFTechRating { get; set; }
    public float SFStars { get; set; }

    // Worth of the map played with each speed modifier, its own item in the worth measure (scores with that modifier,
    // at that modifier's stars), against nomod maps of those stars: as Leaderboard.Worth, which only has nomod scores.
    // Null with too few in-range scores. Not on the Leaderboards page (nomod worth only).
    public float? SSWorth { get; set; }
    public float? FSWorth { get; set; }
    public float? SFWorth { get; set; }

    public List<Vector2> SSCurve { get; set; } = new();
    public List<Vector2> FSCurve { get; set; } = new();
    public List<Vector2> SFCurve { get; set; } = new();

    public List<Vector2>? GetCurve(string modifier) => modifier switch
    {
        "SS" => SSCurve,
        "FS" => FSCurve,
        "SF" => SFCurve,
        _ => null
    };
}
