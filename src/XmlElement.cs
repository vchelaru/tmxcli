using System.Net;
using System.Text;
using System.Xml;

namespace TmxCli;

/// <summary>
/// An XML element with its positions in the source text, so an edit can replace exactly the text it has to.
/// The text is the file decoded as Latin-1: one char per byte, so what isn't edited is written back byte for byte.
/// </summary>
class XmlElement(string name, int start)
{
    readonly Dictionary<string, (string Value, int Start, int End)> attributes = [];

    public string Name => name;
    public List<XmlElement> Children { get; } = [];

    /// <summary>Index of the opening "&lt;".</summary>
    public int Start => start;
    /// <summary>Index just past the opening tag.</summary>
    public int ContentStart { get; private set; }
    /// <summary>Index of the closing tag, or of the element's end when it is self-closing.</summary>
    public int ContentEnd { get; private set; }
    /// <summary>Where the text before any child element ends.</summary>
    public int TextEnd => Children.Count > 0 ? Children[0].Start : ContentEnd;
    /// <summary>Written as &lt;a/&gt;.</summary>
    public bool IsSelfClosing { get; private set; }
    /// <summary>Index just past the element.</summary>
    public int End { get; private set; }

    public string? this[string attribute] => attributes.TryGetValue(attribute, out var a) ? a.Value : null;
    public int AttributeCount => attributes.Count;
    /// <summary>An attribute's text, including the whitespace before it.</summary>
    public (int Start, int End)? AttributeSpan(string attribute) => attributes.TryGetValue(attribute, out var a) ? (a.Start, a.End) : null;
    public IEnumerable<XmlElement> All(string child) => Children.Where(c => c.Name == child);
    public XmlElement? First(string child) => Children.FirstOrDefault(c => c.Name == child);

    /// <summary>Parses the text and returns its root element.</summary>
    public static XmlElement Parse(string text, string file)
    {
        var bom = text.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal) ? 3 : 0;
        var lines = LineStarts(text, bom);
        using var reader = XmlReader.Create(new StringReader(text[bom..]), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        var position = (IXmlLineInfo)reader;
        int Offset() => lines[position.LineNumber - 1] + position.LinePosition - 1;
        XmlElement? root = null;
        var open = new Stack<XmlElement>();
        try
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    var nameAt = Offset();
                    var element = new XmlElement(reader.Name, nameAt - 1);
                    if (open.TryPeek(out var parent)) parent.Children.Add(element); else root = element;
                    var isEmpty = reader.IsEmptyElement;
                    var at = nameAt + element.Name.Length;
                    while (reader.MoveToNextAttribute())
                    {
                        var nameStart = Offset();
                        var quote = text.IndexOfAny(['"', '\''], nameStart);
                        var close = text.IndexOf(text[quote], quote + 1);
                        // `at` is the end of the name or attribute before, so the span takes the whitespace between along.
                        element.attributes[reader.Name] = (Unescape(text[(quote + 1)..close]), at, close + 1);
                        at = close + 1;
                    }
                    element.ContentStart = element.ContentEnd = element.End = text.IndexOf('>', at) + 1;
                    element.IsSelfClosing = isEmpty;
                    if (!isEmpty) open.Push(element);
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    var element = open.Pop();
                    element.ContentEnd = Offset() - 2;
                    element.End = text.IndexOf('>', element.ContentEnd) + 1;
                }
            }
        }
        catch (XmlException e) { throw new CliError($"{file}: malformed XML at line {e.LineNumber}, column {e.LinePosition}"); }
        return root!;
    }

    public static string Unescape(string latin1) => WebUtility.HtmlDecode(Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(latin1)));

    public static string EscapeAttribute(string value) => Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("\r", "&#13;").Replace("\n", "&#10;").Replace("\t", "&#9;")));

    static List<int> LineStarts(string text, int start)
    {
        var starts = new List<int> { start };
        for (var i = start; i < text.Length; i++)
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))) starts.Add(i + 1);
        return starts;
    }
}
