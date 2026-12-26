namespace TmxCli;

/// <summary>Finds things and patches, such as a tree or a pond, that a line between two columns or rows cuts through.</summary>
static class CutPieces
{
    /// <summary>The longest side of a thing. What is longer, such as a road, a forest or the ground, can be made longer.</summary>
    const int Longest = 20;
    /// <summary>The share of a layer from which a tile is ground around things rather than part of them.</summary>
    const double Ground = 0.04;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TmxMap, (Layer Layer, CellBox Box, HashSet<uint> Tiles)[]> known = [];

    /// <returns>What to print for each: its layer and box.</returns>
    public static string[] At(TmxMap map, bool isColumns, int at) => [.. known.GetValue(map, Find)
        .Where(p => (isColumns ? p.Box.Left < at && p.Box.Right > at : p.Box.Top < at && p.Box.Bottom > at)
            // What goes from one edge of the map to the other is a road or a floor.
            && (isColumns ? p.Box.Width < map.Width : p.Box.Height < map.Height) && !Repeats(map, p.Layer, p.Box, isColumns)).Select(p => $"{Text.Quote(p.Layer.Name)} {p.Box}")];

    /// <summary>Finds those that end at the line and go on in the new cells there, so that their last column or row is repeated.</summary>
    /// <param name="cellsAt">The new cells on a layer, by its index and the row or column they are in.</param>
    public static string[] Repeated(TmxMap map, bool isColumns, int at, Func<int, int, uint[]> cellsAt) => [.. known.GetValue(map, Find)
        .Where(p => (isColumns ? p.Box.Left == at || p.Box.Right == at : p.Box.Top == at || p.Box.Bottom == at)
            && (isColumns ? p.Box.Width < map.Width : p.Box.Height < map.Height) && !Repeats(map, p.Layer, p.Box, isColumns)
            && Enumerable.Range(isColumns ? p.Box.Top : p.Box.Left, isColumns ? p.Box.Height : p.Box.Width).Any(line => cellsAt(Array.IndexOf(map.Layers, p.Layer), line).Any(p.Tiles.Contains)))
        .Select(p => $"{Text.Quote(p.Layer.Name)} {p.Box}")];

    /// <summary>Whether a piece is the same thing again and again in this direction, such as a fence, so that it can be longer.</summary>
    static bool Repeats(TmxMap map, Layer layer, CellBox box, bool isColumns)
    {
        var (length, lines) = isColumns ? (box.Width, box.Height) : (box.Height, box.Width);
        uint At(int along, int line) => isColumns ? layer.Gids[(box.Top + line) * map.Width + box.Left + along] : layer.Gids[(box.Top + along) * map.Width + box.Left + line];
        return Enumerable.Range(1, length / 3).Any(p => Enumerable.Range(0, lines).All(line => Enumerable.Range(0, length - p).All(i => At(i, line) == At(i + p, line))));
    }

    static (Layer, CellBox, HashSet<uint>)[] Find(TmxMap map)
    {
        var all = new List<(Layer, CellBox, HashSet<uint>)>();
        foreach (var layer in map.Layers.Where(l => l.Visible && l.MovesWithMap))
        {
            var counts = layer.Gids.GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
            // On a layer without gaps a thing is what differs from the ground.
            var isGround = counts.GetValueOrDefault(0u) * 2 < layer.Gids.Length;
            var seen = new HashSet<int>();
            for (var start = 0; start < layer.Gids.Length; start++)
            {
                if (!IsPart(start) || !seen.Add(start)) continue;
                var piece = new List<int> { start };
                for (var n = 0; n < piece.Count; n++)
                    foreach (var (_, dx, dy) in BlockPainter.Around)
                        if ((piece[n] % map.Width + dx, piece[n] / map.Width + dy) is var (x, y) && x >= 0 && y >= 0 && x < map.Width && y < map.Height
                            && IsPart(y * map.Width + x) && seen.Add(y * map.Width + x)) piece.Add(y * map.Width + x);
                if (CellList.Bounds(map.Width, piece) is var box && box.Width <= Longest && box.Height <= Longest) all.Add((layer, box, [.. piece.Select(i => layer.Gids[i])]));
            }

            bool IsPart(int i) => layer.Gids[i] != 0 && (!isGround || counts[layer.Gids[i]] < layer.Gids.Length * Ground);
        }
        return [.. all];
    }
}
