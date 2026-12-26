namespace TmxCli;

/// <summary>Tile data stored as text: the gids in decimal, separated by commas.</summary>
static class Csv
{
    /// <summary>Where each cell's text is in the source, without the white space around it.</summary>
    public static List<(int Start, int End)> CellSpans(string source, XmlElement data)
    {
        var spans = new List<(int, int)>();
        for (var at = data.ContentStart; at <= data.ContentEnd; at++)
        {
            var comma = source.IndexOf(',', at, data.ContentEnd - at);
            var (start, end) = (at, at = comma < 0 ? data.ContentEnd : comma);
            while (start < end && char.IsWhiteSpace(source[start])) start++;
            while (end > start && char.IsWhiteSpace(source[end - 1])) end--;
            spans.Add((start, end));
        }
        return spans;
    }

    /// <summary>One line per row of cells, each but the last ending in a comma, as Tiled writes it.</summary>
    public static string Encode(uint[] gids, int width, string lineBreak) => string.Join("," + lineBreak, gids.Chunk(width).Select(row => string.Join(",", row)));

    /// <summary>The first line break in the text, or null.</summary>
    public static string? LineBreakOf(string text) => text.IndexOf('\n') is >= 0 and var at ? at > 0 && text[at - 1] == '\r' ? "\r\n" : "\n" : null;
}
