namespace portaBLe.Commands;

public record Command(string Name, Argument[] Arguments, string Description, Func<CommandArguments, Task> Run)
{
    public bool ChangesDatabase { get; init; }
    // What the Commands page asks to confirm before running it
    public string? Warning { get; init; }

    public string Usage => string.Join(' ', Arguments.Select(a => a.Usage));
}

public enum ArgumentType { Database, Flag, Choice, Value }

// What a command takes, for `help` and the Commands page. The command reads it from its CommandArguments.
public record Argument(string Name, ArgumentType Type)
{
    public bool Required { get; init; }
    // Several values
    public bool Many { get; init; }
    public string[] Choices { get; init; } = Array.Empty<string>();
    // What the command uses without it. Needed to give a later value and not this one.
    public string? Default { get; init; }
    public string Description { get; init; } = "";
    public string? Warning { get; init; }

    public string Usage
    {
        get
        {
            var text = Type == ArgumentType.Choice ? string.Join('|', Choices) : Many ? $"{Name} ..." : Name;
            return Required ? $"<{text}>" : $"[{text}]";
        }
    }

    public static readonly Argument Database = new("db", ArgumentType.Database);
    public static Argument Flag(string name, string description) => new(name, ArgumentType.Flag) { Description = description };
    public static Argument Choice(string name, params string[] choices) => new(name, ArgumentType.Choice) { Choices = choices };
    public static Argument Value(string name, string description = "") => new(name, ArgumentType.Value) { Description = description };
}
