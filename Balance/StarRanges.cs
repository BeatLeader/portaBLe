namespace portaBLe.Balance;

// The star ranges the balance tools group maps by: one per star, the last one open
public static class StarRanges
{
    public const double Width = 1;
    public const int Count = 14;

    public static int Of(float stars) => Math.Clamp((int)MathF.Floor(stars / (float)Width), 0, Count - 1);

    public static string NameOf(int band) => band >= Count - 1
        ? FormattableString.Invariant($"{(Count - 1) * Width}+")
        : FormattableString.Invariant($"{band * Width}-{(band + 1) * Width}");
}
