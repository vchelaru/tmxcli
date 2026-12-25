namespace TmxCli;

/// <summary>A layer name in which each * stands for any text.</summary>
class NamePattern(string text)
{
    readonly string[] parts = text != "" ? text.Split('*') : throw new CliError("a layer name is empty");

    public int Stars => parts.Length - 1;

    public bool Matches(string name)
    {
        if (Stars == 0) return name == text;
        if (!name.StartsWith(parts[0], StringComparison.Ordinal)) return false;
        var at = parts[0].Length;
        foreach (var part in parts[1..^1])
        {
            var found = name.IndexOf(part, at, StringComparison.Ordinal);
            if (found < 0) return false;
            at = found + part.Length;
        }
        return name.Length - at >= parts[^1].Length && name.EndsWith(parts[^1], StringComparison.Ordinal);
    }

    /// <summary>What a matching name has in place of this pattern's only *.</summary>
    public string StarOf(string name) => name[parts[0].Length..^parts[1].Length];

    /// <summary>This pattern as a name, with the * filled in.</summary>
    public string Fill(string starText) => text.Replace("*", starText);

    public override string ToString() => text;
}
