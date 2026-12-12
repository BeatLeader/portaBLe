using portaBLe.DB;
using System.Globalization;

namespace portaBLe.Commands;

// A command's arguments: [file.db] [Group.Name=value ...] and whatever else the command takes, in any order
public class CommandArguments
{
    public static readonly string WebRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

    // wwwroot/Database.db when none is given
    public string DatabasePath { get; }
    public List<string> Settings { get; }
    // Neither the database nor a setting
    public List<string> Others { get; }

    public CommandArguments(IEnumerable<string> arguments)
    {
        var all = arguments.ToList();
        var database = all.FirstOrDefault(a => a.EndsWith(".db", StringComparison.OrdinalIgnoreCase));
        DatabasePath = database != null ? Path.GetFullPath(database) : Path.Combine(WebRoot, Databases.DefaultFile);
        Settings = all.Where(a => a.Contains('=')).ToList();
        Others = all.Where(a => a != database && !a.Contains('=')).ToList();
        foreach (var setting in Settings) CommandSettings.Apply(setting);
    }

    public bool Has(string flag) => Others.Contains(flag);

    public string? At(int index) => Others.ElementAtOrDefault(index);

    public int IntAt(int index, int otherwise) => At(index) is string value ? int.Parse(value) : otherwise;

    public float[] Numbers() => Others
        .Select(a => float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : (float?)null)
        .OfType<float>().ToArray();

    public Task<AppContext> OpenDatabase() => Databases.OpenAsync(DatabasePath);

    public Task<AppContext> OpenReadOnly() => Databases.OpenReadOnlyAsync(DatabasePath);
}
