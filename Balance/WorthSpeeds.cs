namespace portaBLe.Balance;

// Worth is measured per map and speed modifier (an "item": map * Count + speed), each at its own stars
public static class WorthSpeeds
{
    public static readonly string[] Names = { "none", "SS", "FS", "SF" };
    public static int Count => Names.Length;

    // The speed modifier a score's worth counts for: its first one. -1 for NF, which no worth counts.
    public static sbyte OfWorth(string modifiers) =>
        modifiers.ToUpperInvariant().Split(',').Contains("NF") ? (sbyte)-1 : OfPp(modifiers);

    // The speed modifier whose ratings a score's pp uses (NF isn't special: its pp is 0 either way)
    public static sbyte OfPp(string modifiers)
    {
        foreach (var modifier in modifiers.ToUpperInvariant().Split(','))
        {
            int i = Array.IndexOf(Names, modifier);
            if (i > 0) return (sbyte)i;
        }
        return 0;
    }
}
