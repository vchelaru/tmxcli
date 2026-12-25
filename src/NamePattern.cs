namespace TmxCli;

/// <summary>A layer name in which one * may stand for any text.</summary>
class NamePattern
{
    readonly string text;
    readonly int star;

    public NamePattern(string text)
    {
        this.text = text;
        star = text.IndexOf('*');
        if (text == "" || star != text.LastIndexOf('*')) throw new CliError($"expected a layer name with at most one *, got {Text.Quote(text)}");
    }

    public bool HasStar => star >= 0;

    public bool Matches(string name) => !HasStar ? name == text
        : name.Length >= text.Length - 1 && name.StartsWith(text[..star], StringComparison.Ordinal) && name.EndsWith(text[(star + 1)..], StringComparison.Ordinal);

    /// <summary>The part of a matching name that the * stands for.</summary>
    public string StarOf(string name) => name[star..(name.Length - (text.Length - star - 1))];

    /// <summary>This pattern as a name, with the * filled in.</summary>
    public string Fill(string starText) => text.Replace("*", starText);

    public override string ToString() => text;
}
