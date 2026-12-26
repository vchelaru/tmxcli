namespace TmxCli;

/// <summary>The shape to paint: what happens to each cell. '#' is terrain, '-' none, '/' and '\' slopes. Cells that aren't in it stay.</summary>
class TerrainDrawing(TmxMap map, Dictionary<int, char>? cells = null)
{
    public Dictionary<int, char> Cells { get; } = cells ?? [];
    /// <summary>The sides where the terrain goes on past the shape, so that it has no edge there.</summary>
    public Sides Open { get; init; }
    /// <summary>What to say about it when it is painted.</summary>
    public List<string> Notes { get; } = [];
    /// <summary>Cells that should have no terrain, but have something that this terrain doesn't know as its own.</summary>
    public List<int> Unknown { get; } = [];

    public void Fill(CellBox box, char what)
    {
        foreach (var (x, y) in BlockPainter.CellsOf(box)) Cells[y * map.Width + x] = what;
    }

    /// <summary>The shape as --at and --draw take it.</summary>
    public string Show()
    {
        var bounds = CellList.Bounds(map.Width, [.. Cells.Keys]);
        var rows = Enumerable.Range(bounds.Top, bounds.Height).Select(y => string.Concat(Enumerable.Range(bounds.Left, bounds.Width).Select(x => Cells.GetValueOrDefault(y * map.Width + x, '.'))));
        return $"--at {bounds.Left},{bounds.Top} --draw '\n{string.Join("\n", rows)}'";
    }

    /// <param name="text">Rows on lines of their own or separated by |.</param>
    /// <param name="left">The column of its first character.</param>
    public void Draw(string text, int left, int top)
    {
        var rows = text.ReplaceLineEndings("\n").Split('\n', '|').ToList();
        // The line breaks after the opening quote and before the closing one.
        if (rows.Count > 1 && rows[0] == "") rows.RemoveAt(0);
        if (rows.Count > 1 && rows[^1] == "") rows.RemoveAt(rows.Count - 1);
        for (var y = 0; y < rows.Count; y++)
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] is not ('#' or '-' or '/' or '\\' or '.'))
                    throw new CliError($"--draw row {y + 1} has {Text.Quote($"{rows[y][x]}")}; it takes # for terrain, - to erase, / and \\ for slopes and . for a cell that stays as it is");
                if (rows[y][x] == '.') continue;
                if (left + x < 0 || top + y < 0 || left + x >= map.Width || top + y >= map.Height) throw new CliError($"--draw: the {rows[y][x]} in row {y + 1}, column {x + 1} is at {left + x},{top + y}, outside the {map.Width}x{map.Height} map; the drawing's top left is at {left},{top}");
                Cells[(top + y) * map.Width + left + x] = rows[y][x];
            }
    }
}
