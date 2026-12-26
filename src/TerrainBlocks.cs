namespace TmxCli;

/// <summary>Finds "tmxcli block" commands that paint a shape as rectangles, for terrain that is made of blocks and has no inner corners.</summary>
static class TerrainBlocks
{
    /// <summary>More than this many blocks isn't a shape that a map builds from them.</summary>
    const int Most = 6;

    /// <param name="places">Boxes in the source with the terrain.</param>
    /// <param name="layer">The layer to paint on.</param>
    /// <param name="shape">The cells to paint.</param>
    /// <param name="tiles">The terrain's tiles. A block with another one, such as water, isn't the same.</param>
    /// <returns>Lines for "tmxcli batch", or null when no block in these places can paint it.</returns>
    public static string? Lines(TmxMap map, TmxMap source, IEnumerable<CellBox> places, HashSet<uint> edgeTiles, string layer, HashSet<int> shape, HashSet<uint> tiles, bool join)
    {
        var parts = Parts(map.Width, shape);
        if (parts.Length > Most) return null;
        var tried = new HashSet<CellBox>();
        foreach (var place in places)
            for (var size = 5; size <= 12; size++)
                for (var width = 3; width <= Math.Min(size - 2, place.Width); width++)
                    if (size - width is var height && height <= place.Height)
                        foreach (var (x, y) in BlockPainter.CellsOf(new(place.Left, place.Top, place.Right - width + 1, place.Bottom - height + 1)))
                            if (new CellBox(x, y, x + width, y + height) is var box && tried.Add(box) && Try(box) is { } found) return found;
        return null;

        string? Try(CellBox box)
        {
            // Nearly all boxes fail here, which is cheaper than to read them as a block.
            if (!source.Layers.Any(l => l.Visible && new[] { (box.Left, box.Top), (box.Right - 1, box.Top) }.All(c => edgeTiles.Contains(l.Gids[c.Item2 * source.Width + c.Item1])))) return null;
            try
            {
                var example = new BlockExample(source, box, map, null, layer);
                if (!example.Layers[0].Cells.All(tiles.Contains)) return null;
                var painter = new BlockPainter(map, [example]);
                foreach (var part in parts) painter.Paint(part, Sides.None, join);
                var options = (source == map ? "" : $" --from {Text.Quote(source.File)}") + (example.ArtLayer == layer ? "" : $" --to-layer {Text.Quote(layer)}") + (join ? "" : " --no-join");
                return string.Join("\n", parts.Select(p => $"  block --like {box} --box {p}{options}"));
            }
            catch (CliError) { return null; }
        }
    }

    /// <summary>Rectangles that make up a shape. Each goes from a row of it down as far as the shape is as wide, so that a hill's lower ones come first.</summary>
    static CellBox[] Parts(int mapWidth, HashSet<int> shape)
    {
        var all = new List<CellBox>();
        foreach (var start in shape.Where(i => i % mapWidth == 0 || !shape.Contains(i - 1)))
        {
            var (x, y) = (start % mapWidth, start / mapWidth);
            var (right, bottom) = (x + 1, y + 1);
            while (right < mapWidth && shape.Contains(y * mapWidth + right)) right++;
            while (Enumerable.Range(x, right - x).All(c => shape.Contains(bottom * mapWidth + c))) bottom++;
            all.Add(new(x, y, right, bottom));
        }
        return [.. all.Where(a => !all.Any(b => a != b && b.Left <= a.Left && b.Top <= a.Top && b.Right >= a.Right && b.Bottom >= a.Bottom)).OrderByDescending(a => a.Top).ThenBy(a => a.Left)];
    }
}
