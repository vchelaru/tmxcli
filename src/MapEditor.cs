using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace TmxCli;

/// <summary>
/// Collects replacements of spans of a map's text. Everything outside the spans is written back unchanged,
/// so the XML is never saved from a parsed document.
/// </summary>
class MapEditor(TmxMap map)
{
    readonly List<(int Start, int End, string Text)> edits = [];

    public bool HasEdits => edits.Count > 0;

    public void Replace(int start, int end, string text) => edits.Add((start, end, text));

    public void SetAttribute(XmlElement element, string name, string value, string addAfter)
    {
        var text = $" {name}=\"{XmlElement.EscapeAttribute(value)}\"";
        if (element.AttributeSpan(name) is { } span) Replace(span.Start, span.End, text);
        else { var at = element.AttributeSpan(addAfter)!.Value.End; Replace(at, at, text); }
    }

    public void RemoveAttribute(XmlElement element, string name)
    {
        var (start, end) = element.AttributeSpan(name)!.Value;
        Replace(start, end, "");
    }

    /// <summary>Replaces a layer's cells. Its data text is left alone when nothing changes.</summary>
    /// <returns>How many cells changed.</returns>
    public int SetCells(Layer layer, uint[] gids)
    {
        var changed = gids.Where((g, i) => g != layer.Gids[i]).Count();
        if (changed == 0) return 0;
        var data = layer.Element.First("data")!;
        var old = map.Source[data.ContentStart..data.ContentEnd];
        var base64 = old.Trim();
        var start = data.ContentStart + old.IndexOf(base64, StringComparison.Ordinal);
        Replace(start, start + base64.Length, Encode(gids));
        return changed;
    }

    public static string Encode(uint[] gids)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal)) gzip.Write(MemoryMarshal.AsBytes<uint>(gids));
        return Convert.ToBase64String(output.ToArray());
    }

    public void Save(string path)
    {
        if (!path.EndsWith(".tmx", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .tmx path: {path}");
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        foreach (var relative in map.Tilesets.Select(t => t.RelativePath).OfType<string>())
            if (!File.Exists(Path.GetFullPath(relative, folder)))
                throw new CliError($"can't write {path}: its tileset path {relative} would not resolve from that folder. Write next to the original map");
        var text = new StringBuilder();
        var at = 0;
        foreach (var edit in edits.OrderBy(e => e.Start).ThenBy(e => e.End))
        {
            text.Append(map.Source, at, edit.Start - at).Append(edit.Text);
            at = edit.End;
        }
        text.Append(map.Source, at, map.Source.Length - at);
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(text.ToString()));
    }
}
