using System.Text;

namespace TmxCli;

/// <summary>
/// Collects replacements of spans of a file's text. Everything outside the spans is written back unchanged,
/// so the XML is never saved from a parsed document.
/// </summary>
/// <remarks>The handling of indentation, self-closing tags and emptied elements follows FlatRedBall2's TsxWriter.</remarks>
class TextEditor(string source, XmlElement root)
{
    readonly List<(int Start, int End, string Text)> edits = [];

    /// <summary>How this file ends a self-closing tag: Tiled writes "/>", some other tools " />".</summary>
    public string SelfClose { get; } = source.IndexOf("/>", StringComparison.Ordinal) is > 0 and var i && source[i - 1] == ' ' ? " />" : "/>";

    public bool HasEdits => edits.Count > 0;

    public void Replace(int start, int end, string text) => edits.Add((start, end, text));

    /// <summary>Writes an attribute. A new one goes where Tiled would put it.</summary>
    /// <param name="order">The element's attributes in Tiled's order, separated by spaces.</param>
    public void SetAttribute(XmlElement element, string name, string value, string order)
    {
        var text = $" {name}=\"{XmlElement.EscapeAttribute(value)}\"";
        if (element.AttributeSpan(name) is { } span) Replace(span.Start, span.End, text);
        else
        {
            var before = order.Split(' ').TakeWhile(a => a != name).Select(a => element.AttributeSpan(a)?.End).OfType<int>();
            var at = before.Append(element.Start + 1 + element.Name.Length).Max();
            Replace(at, at, text);
        }
    }

    /// <summary>Writes the attribute, or removes it when the value is null. Does nothing when it already is so.</summary>
    public void SetOrRemoveAttribute(XmlElement element, string name, string? value, string order)
    {
        if (element[name] == value) return;
        if (value != null) SetAttribute(element, name, value, order);
        else
        {
            var (start, end) = element.AttributeSpan(name)!.Value;
            Replace(start, end, "");
        }
    }

    /// <summary>Where the line break and indentation before the element start, or the element when it is not first on its line.</summary>
    public int LeadStart(XmlElement element)
    {
        var at = element.Start;
        while (at > 0 && source[at - 1] is ' ' or '\t') at--;
        if (at == 0 || source[at - 1] is not ('\n' or '\r')) return element.Start;
        return at - (source[at - 1] == '\n' && at > 1 && source[at - 2] == '\r' ? 2 : 1);
    }

    /// <summary>The line break and indentation before the element.</summary>
    public string Lead(XmlElement element) => source[LeadStart(element)..element.Start];

    public string ChildLead(XmlElement element) => element.Children.Count > 0 ? Lead(element.Children[0]) : Deeper(Lead(element));

    /// <summary>The lead of a child: one more of the indentation that the root's children have.</summary>
    public string Deeper(string lead) =>
        lead == "" || root.Children.Count == 0 ? lead : lead + Lead(root.Children[0]).TrimStart('\r', '\n');

    /// <summary>Adds text before everything inside the element. The text starts with its own lead.</summary>
    public void Prepend(XmlElement element, string text)
    {
        if (element.Children.Count == 0) Append(element, text);
        else Replace(element.ContentStart, element.ContentStart, text);
    }

    /// <summary>Adds text after everything inside the element. The text starts with its own lead.</summary>
    public void Append(XmlElement element, string text)
    {
        if (element.IsSelfClosing)
        {
            Replace(TagEnd(element), element.End, $">{text}{Lead(element)}</{element.Name}>");
            return;
        }
        var end = element.ContentEnd;
        while (end > element.ContentStart && char.IsWhiteSpace(source[end - 1])) end--;
        if (end == element.ContentStart) Replace(end, element.ContentEnd, text + Lead(element));
        else Replace(end, end, text);
    }

    public void Remove(XmlElement element) => Replace(LeadStart(element), element.End, "");

    /// <summary>Removes children, and makes the element self-closing when that empties it.</summary>
    public void RemoveChildren(XmlElement element, IReadOnlyCollection<XmlElement> children)
    {
        if (children.Count > 0 && children.Count == element.Children.Count) Replace(TagEnd(element), element.End, SelfClose);
        else foreach (var child in children) Remove(child);
    }

    /// <summary>Where the opening tag's attributes end.</summary>
    int TagEnd(XmlElement element)
    {
        var at = element.ContentStart - (element.IsSelfClosing ? 2 : 1);
        while (char.IsWhiteSpace(source[at - 1])) at--;
        return at;
    }

    /// <param name="original">The file that was read.</param>
    /// <param name="relativePaths">Paths in the file. Those that resolve now have to resolve from the output's folder too.</param>
    protected static void CheckOutput(string path, string original, string extension, string pathKind, IEnumerable<string> relativePaths)
    {
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a {extension} path: {path}");
        foreach (var relative in relativePaths)
            if (Resolves(relative, original) && !Resolves(relative, path))
                throw new CliError($"can't write {path}: its {pathKind} path {relative} would not resolve from that folder. Write next to the original");

        static bool Resolves(string relative, string file) => File.Exists(Path.GetFullPath(relative, Path.GetDirectoryName(Path.GetFullPath(file))!));
    }

    protected void Write(string path) => File.WriteAllBytes(path, Encoding.Latin1.GetBytes(Apply()));

    /// <summary>The file's text with the edits made.</summary>
    public string Apply()
    {
        var text = new StringBuilder();
        var at = 0;
        foreach (var edit in edits.OrderBy(e => e.Start).ThenBy(e => e.End))
        {
            text.Append(source, at, edit.Start - at).Append(edit.Text);
            at = edit.End;
        }
        return text.Append(source, at, source.Length - at).ToString();
    }
}
