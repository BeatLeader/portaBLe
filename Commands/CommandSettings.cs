using beatleader_analyzer.BeatmapScanner.Helper;
using Analyzer.BeatmapScanner.Algorithm;
using Analyzer.BeatmapScanner.Parity;
using portaBLe.Balance;
using portaBLe.Balance.Reweighting;
using RatingAPI.Curves;
using RatingAPI.Pp;
using RatingAPI.Ratings;
using System.Globalization;
using System.Reflection;

namespace portaBLe.Commands;

// Settings given to a command as Group.Name=value (Pp.TechWeight=5.5), to try values without changing the code
public static class CommandSettings
{
    // Each group's class, and the object that holds the values (null: static members)
    private static readonly Dictionary<string, (Type Type, Func<object?> Target)> Groups = new()
    {
        ["Pp"] = (typeof(PpFormula), () => PpFormula.Current),
        ["Curve"] = (typeof(CurveSettings), () => CurveSettings.Current),
        ["Acc"] = (typeof(AccRating), () => null),
        ["Tech"] = (typeof(TechRating), () => null),
        ["Pass"] = (typeof(PassRating), () => null),
        ["Speed"] = (typeof(SpeedBlend), () => null),
        ["Worth"] = (typeof(WorthMeasure), () => null),
        ["Fit"] = (typeof(PlayerAdjustedFit), () => null),
        ["Reweight"] = (typeof(ReweightSettings), () => null),
        ["Tuner"] = (typeof(BalanceTuner), () => null),
        ["RatedWith"] = (typeof(RatingConstants), () => BalanceTuner.RatedWith),
    };

    public static IEnumerable<string> GroupNames => Groups.Keys.Append("Jumps").Append("Parity");

    // Every setting that takes a single value, with the one in the code
    public static IEnumerable<(string Name, string Value)> All()
    {
        var settings = Groups.SelectMany(g => ValuesOf(g.Value.Type, g.Value.Target(), g.Key)).ToList();
        // Its yes/no settings are given as 1 and 0
        settings.AddRange(ValuesOf(typeof(SustainedJumps), null, "Jumps").Select(s => (s.Name, s.Value switch { "True" => "1", "False" => "0", _ => s.Value })));
        settings.Add(("Parity", "ml"));
        settings.AddRange(ValuesOf(typeof(ParityPredictor), null, "Parity"));
        settings.AddRange(ValuesOf(typeof(ParityCosts), ParityPredictor.FlowCosts, "Parity.flow"));
        settings.AddRange(ValuesOf(typeof(ParityCosts), ParityPredictor.MixedCosts, "Parity.mixed"));
        settings.AddRange(ValuesOf(typeof(ParityCosts), ParityPredictor.ResetCosts, "Parity.reset"));
        return settings;
    }

    // The settings that change what the Analyzer returns (the rating cache's key, RatingCache)
    public static IEnumerable<(string Name, string Value)> AnalyzerSettings() => All()
        .Where(s => s.Name.StartsWith("Tech.") || s.Name.StartsWith("Pass.") || s.Name.StartsWith("Jumps.") || s.Name.StartsWith("Parity."))
        .Append(("Parity", ParityModel.Current == null ? "dp" : "ml"));

    private static IEnumerable<(string Name, string Value)> ValuesOf(Type type, object? target, string group) => type
        .GetProperties(BindingFlags.Public | (target == null ? BindingFlags.Static : BindingFlags.Instance))
        .Where(p => p.CanWrite && (p.PropertyType == typeof(double) || p.PropertyType == typeof(int) || p.PropertyType == typeof(bool)))
        .Select(p => ($"{group}.{p.Name}", Convert.ToString(p.GetValue(target), CultureInfo.InvariantCulture)!));

    public static void Apply(string setting)
    {
        var (key, value) = Split(setting, '=');
        if (key == "Parity") UseParity(value);
        else
        {
            var (group, name) = Split(key, '.');
            if (group == "Jumps") SustainedJumps.Set(name, Number(value));
            else if (group == "Parity") ParityPredictor.Set(name, Number(value));
            else if (Groups.TryGetValue(group, out var found)) Set(found.Type, found.Target(), name, value);
            else throw new ArgumentException($"No setting group {group} (groups: {string.Join(", ", GroupNames)})");
        }
        Console.WriteLine($"{key} = {value}");
    }

    private static void Set(Type type, object? target, string name, string value)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        object Converted(Type to) => Convert.ChangeType(value, to, CultureInfo.InvariantCulture);
        if (type.GetProperty(name, flags) is { CanWrite: true } property) property.SetValue(target, Converted(property.PropertyType));
        else if (type.GetField(name, flags) is { IsLiteral: false, IsInitOnly: false } field) field.SetValue(target, Converted(field.FieldType));
        else throw new ArgumentException($"No setting {name} in {type.Name}");
    }

    // ml: the parity model. dp: the rule based predictor it replaced, to compare.
    private static void UseParity(string name) => ParityModel.Current = name switch
    {
        "ml" => new MlParityModel(),
        "dp" => null,
        _ => throw new ArgumentException($"Parity={name}: ml or dp"),
    };

    private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    private static (string Before, string After) Split(string text, char separator)
    {
        var parts = text.Split(separator, 2);
        return parts.Length == 2 ? (parts[0], parts[1]) : throw new ArgumentException($"{text}: expected Group.Name=value");
    }
}
