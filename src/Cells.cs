namespace TmxCli;

/// <summary>A box of cells. Right and Bottom are exclusive.</summary>
record struct CellBox(int Left, int Top, int Right, int Bottom)
{
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    /// <summary>The cells in it, row by row.</summary>
    public readonly IEnumerable<(int X, int Y)> Cells
    {
        get
        {
            var (left, top, width, height) = (Left, Top, Width, Height);
            return from y in Enumerable.Range(top, height) from x in Enumerable.Range(left, width) select (x, y);
        }
    }

    /// <summary>"x,y,w,h", as the --box option takes it.</summary>
    public override readonly string ToString() => $"{Left},{Top},{Width},{Height}";

    /// <summary>The box itself, or an error when part of it is off the map.</summary>
    public readonly CellBox InsideOf(TmxMap map) => Left < 0 || Top < 0 || Right > map.Width || Bottom > map.Height
        ? throw new CliError($"box {this} is outside the {map.Width}x{map.Height} map {map.File}")
        : this;

    public static CellBox Parse(TmxMap map, string box, string option = "box") => Numbers(box, 4) is [var x, var y, > 0 and var w, > 0 and var h]
        ? new CellBox(x, y, x + w, y + h).InsideOf(map)
        : throw new CliError($"expected --{option} x,y,w,h in whole cells, w and h > 0: {box}");

    public static CellBox ParseCell(TmxMap map, string at)
    {
        var (x, y) = ParsePair(at);
        return new CellBox(x, y, x + 1, y + 1).InsideOf(map);
    }

    public static (int X, int Y) ParsePair(string pair) => Numbers(pair, 2) is [var x, var y]
        ? (x, y)
        : throw new CliError($"expected x,y in whole cells: {pair}");

    static int[]? Numbers(string list, int count)
    {
        var parts = list.Split(',');
        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++) if (!int.TryParse(parts[i], out numbers[i])) return null;
        return numbers.Length == count ? numbers : null;
    }
}

/// <summary>The sides of a cell or a shape.</summary>
[Flags]
enum Sides { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

/// <summary>Prints lists of cell indexes.</summary>
static class CellList
{
    /// <summary>A layer's cells moved onto a map of another size. What falls outside of it is gone, and the rest of it is empty.</summary>
    public static uint[] Resized(uint[] gids, int oldWidth, int width, int height, int offsetX, int offsetY)
    {
        var resized = new uint[width * height];
        for (var i = 0; i < gids.Length; i++)
            if ((i % oldWidth + offsetX, i / oldWidth + offsetY) is var (x, y) && x >= 0 && y >= 0 && x < width && y < height) resized[y * width + x] = gids[i];
        return resized;
    }

    public static CellBox Bounds(int mapWidth, List<int> cells) => new(
        cells.Min(i => i % mapWidth), cells.Min(i => i / mapWidth), cells.Max(i => i % mapWidth) + 1, cells.Max(i => i / mapWidth) + 1);

    /// <summary>One line per row: "  12: 3-9,14".</summary>
    public static IEnumerable<string> Lines(int mapWidth, List<int> cells) => cells.GroupBy(i => i / mapWidth).Select(row => $"  {row.Key}: {Runs(row.Select(i => i % mapWidth))}");

    /// <summary>Those lines for cells in any order, indented for the output of an edit.</summary>
    public static string Rows(TmxMap map, IEnumerable<int> cells) => string.Join("\n", Lines(map.Width, [.. cells.Distinct().Order()]).Select(l => "  " + l));

    /// <summary>"replaced 3 cells of other tiles: Trees:4 x2, Trees:5 x1".</summary>
    public static string Replaced(TmxMap map, uint[] gids) => $"replaced {gids.Length} cells of other tiles: {string.Join(", ", gids.GroupBy(g => g).OrderByDescending(g => g.Count()).Select(g => $"{map.TileName(g.Key)} x{g.Count()}"))}";

    /// <summary>What to say about cells that a layer's new terrain took: the tiles that were there, and the layers that are in front.</summary>
    public static IEnumerable<string> OverOthers(TmxMap map, string layer, int[] cells)
    {
        var old = map.FindLayer(layer).Gids;
        uint[] covered = [.. cells.Select(i => old[i]).Where(g => g != 0)];
        if (covered.Length > 0) yield return Replaced(map, covered);
        var behind = map.Layers.SkipWhile(l => l.Name != layer).Skip(1).Where(l => l.Visible && l.MovesWithMap)
            .Select(l => (l.Name, Cells: cells.Where(i => l.Gids[i] != 0).ToArray())).Where(l => l.Cells.Length > 0).ToArray();
        if (behind.Length > 0) yield return $"what is on {string.Join(" and ", behind.Select(l => Text.Quote(l.Name)))} stays in front of it here:\n{Rows(map, behind.SelectMany(l => l.Cells))}";
    }

    /// <summary>"3-9,14".</summary>
    public static string Runs(IEnumerable<int> numbers)
    {
        var runs = new List<(int First, int Last)>();
        foreach (var x in numbers)
            if (runs.Count > 0 && runs[^1].Last == x - 1) runs[^1] = (runs[^1].First, x);
            else runs.Add((x, x));
        return string.Join(",", runs.Select(r => r.First == r.Last ? $"{r.First}" : $"{r.First}-{r.Last}"));
    }
}
