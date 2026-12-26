namespace TmxCli;

/// <summary>
/// Tells where one piece of terrain ends and another begins although their cells touch, such as a hill that stands on the floor or blocks
/// stacked on each other: the tile there has an edge toward the other. A tile has an edge at a side where it is seen with only the ground or a gap beyond it.
/// </summary>
class TerrainEdges
{
    static readonly int[] SideList = [0, 2, 4, 6];

    readonly TmxMap source;
    readonly Layer layer;
    readonly HashSet<uint> tiles, ignored;
    /// <summary>By tile, for each side: how often the terrain ends there, goes on, and goes on with the same tile.</summary>
    readonly Dictionary<uint, (int Open, int Closed, int Same)[]> seen = [];
    readonly Dictionary<Sides, Dictionary<uint, int>> byOpen = [];

    /// <param name="tiles">The terrain's tiles, whose use in the whole layer counts.</param>
    /// <param name="around">What is around the terrain, or 0 on a layer with gaps. Any other tile beside it tells nothing, since it can be more of the terrain.</param>
    /// <param name="ignored">Those that have an edge in the middle, which are slopes.</param>
    public TerrainEdges(TmxMap source, Layer layer, HashSet<uint> tiles, HashSet<uint> around, HashSet<uint> ignored)
    {
        (this.source, this.layer, this.tiles, this.ignored) = (source, layer, tiles, ignored);
        for (var i = 0; i < layer.Gids.Length; i++)
        {
            var gid = layer.Gids[i];
            if (!tiles.Contains(gid) || ignored.Contains(gid)) continue;
            if (!seen.TryGetValue(gid, out var sides)) seen[gid] = sides = new (int, int, int)[4];
            foreach (var side in SideList)
                if (Next(i, side) is { } next)
                    if (around.Contains(layer.Gids[next])) sides[side / 2].Open++;
                    else if (tiles.Contains(layer.Gids[next]))
                    {
                        sides[side / 2].Closed++;
                        if (layer.Gids[next] == gid) sides[side / 2].Same++;
                    }
            var alike = byOpen.TryGetValue(OpenAt(i), out var known) ? known : byOpen[OpenAt(i)] = [];
            alike[gid] = alike.GetValueOrDefault(gid) + 1;
        }
    }

    int? Next(int cell, int side)
    {
        var (dx, dy) = TerrainRole.Direction(side);
        var (x, y) = (cell % source.Width + dx, cell / source.Width + dy);
        return x < 0 || y < 0 || x >= source.Width || y >= source.Height ? null : y * source.Width + x;
    }

    Sides OpenAt(int cell) => TerrainRole.From(d => d % 2 != 0 || Next(cell, d) is not { } next || tiles.Contains(layer.Gids[next])).Open;

    /// <summary>
    /// Whether a tile has an edge at a side. One that repeats there, such as plain brick or a wall's side, has none, although it can be the last.
    /// Neither has one of several plain tiles that is there by chance, which a floor below hills isn't, since it repeats along its edge.
    /// </summary>
    bool HasEdge(uint gid, int side)
    {
        if (seen.GetValueOrDefault(gid) is not { } sides || sides[side / 2] is not { Open: > 0 } s) return false;
        if (s.Open > s.Closed) return true;
        var (one, other) = (sides[(side / 2 + 1) % 4], sides[(side / 2 + 3) % 4]);
        return s.Same * 4 <= s.Closed && (s.Open * 4 >= s.Closed || (one.Same + other.Same) * 2 > one.Closed + other.Closed);
    }

    public bool HasEdge(uint gid) => SideList.Any(side => HasEdge(gid, side));

    /// <summary>Whether the tile in a cell has an edge at a side where the terrain goes on, and other tiles there have none.</summary>
    public bool IsSeam(int cell, int side) => ShowsEdge(cell, side) && layer.Gids[cell] is var gid
        && byOpen[OpenAt(cell)].Any(p => p.Key != gid && seen[p.Key][side / 2] is { Open: 0 } s && s.Closed * 4 >= seen[gid][side / 2].Closed);

    bool ShowsEdge(int cell, int side) =>
        layer.Gids[cell] is var gid && !ignored.Contains(gid) && Next(cell, side) is { } next && tiles.Contains(layer.Gids[next]) && !ignored.Contains(layer.Gids[next]) && HasEdge(gid, side);

    /// <summary>Whether the tile in a cell has an edge at any side where the terrain goes on, even if the layer has no other tile for such a place.</summary>
    public bool ShowsEdge(int cell) => SideList.Any(side => ShowsEdge(cell, side));

    public bool IsSeam(int cell) => SideList.Any(side => IsSeam(cell, side));

    /// <summary>Splits connected terrain at its seams, the biggest part first. Parts that share a tile with an edge are the same kind and stay together.</summary>
    public List<HashSet<int>> Kinds(HashSet<int> cells)
    {
        var parts = new List<HashSet<int>>();
        var rest = cells.ToHashSet();
        while (rest.Count > 0)
        {
            var open = new Queue<int>([rest.First()]);
            var part = new HashSet<int>();
            while (open.TryDequeue(out var cell))
                if (rest.Remove(cell))
                {
                    part.Add(cell);
                    foreach (var side in SideList)
                        if (Next(cell, side) is { } next && rest.Contains(next) && !IsSeam(cell, side) && !IsSeam(next, (side + 4) % 8)) open.Enqueue(next);
                }
            parts.Add(part);
        }
        var kinds = new List<HashSet<int>>();
        foreach (var part in parts.OrderByDescending(p => p.Count))
        {
            var edges = EdgeTiles(part);
            var same = kinds.Where(k => EdgeTiles(k).Overlaps(edges)).ToArray();
            kinds.RemoveAll(same.Contains);
            kinds.Add([.. part, .. same.SelectMany(k => k)]);
        }
        return [.. kinds.OrderByDescending(k => k.Count).Select(k => cells.Where(k.Contains).ToHashSet())];
    }

    public HashSet<uint> EdgeTiles(IEnumerable<int> cells) => [.. cells.Select(i => layer.Gids[i]).Distinct().Where(g => HasEdge(g))];
}

/// <summary>Finds the terrain that is in a box, and boxes with more of it.</summary>
static class TerrainExample
{
    /// <summary>Boxes around the other places in a layer that have one of these tiles with an edge.</summary>
    /// <param name="tiles">All tiles of the terrain that are known.</param>
    /// <param name="known">The cells that are in an example already.</param>
    public static IEnumerable<CellBox> Places(TmxMap source, Layer layer, HashSet<uint> tiles, HashSet<uint> edgeTiles, HashSet<int> known)
    {
        var rest = Enumerable.Range(0, layer.Gids.Length).Where(i => tiles.Contains(layer.Gids[i]) && !known.Contains(i)).ToHashSet();
        while (rest.Count > 0)
        {
            var (place, open) = (new List<int>(), new Queue<int>([rest.First()]));
            while (open.TryDequeue(out var cell))
                if (rest.Remove(cell))
                {
                    place.Add(cell);
                    foreach (var (dx, dy) in PatchRole.Around)
                        if (cell % source.Width + dx is var x && x >= 0 && x < source.Width) open.Enqueue(cell + dy * source.Width + dx);
                }
            if (!place.Any(i => edgeTiles.Contains(layer.Gids[i]))) continue;
            // Tiles that the example lacks can be around those it has, so the box grows until nothing goes on past it.
            var bounds = CellList.Bounds(source.Width, place);
            for (var more = 1; more <= 4; more++)
            {
                var box = new CellBox(Math.Max(0, bounds.Left - more), Math.Max(0, bounds.Top - more), Math.Min(source.Width, bounds.Right + more), Math.Min(source.Height, bounds.Bottom + more));
                var cells = In(source, box, layer.Name, isRequired: false).Cells;
                if (!cells.Overlaps(place)) continue;
                var found = CellList.Bounds(source.Width, [.. cells]);
                if (more < 4 && ((found.Left == box.Left && box.Left > 0) || (found.Top == box.Top && box.Top > 0) || (found.Right == box.Right && box.Right < source.Width) || (found.Bottom == box.Bottom && box.Bottom < source.Height))) continue;
                yield return box;
                break;
            }
        }
    }

    /// <summary>The terrain in a box: the biggest connected piece of what differs from the tiles around it, which come with it. Those are 0 on a layer with gaps.</summary>
    public static (Layer Layer, HashSet<int> Cells, HashSet<uint> Around) In(TmxMap source, CellBox box, string? layer, bool isRequired = true)
    {
        var found = (layer != null ? [source.FindLayer(layer)] : source.Layers.Where(l => l.Visible && l.MovesWithMap)).Select(l => Piece(l) is var (cells, around) ? (Layer: l, Cells: cells, Around: around) : default).Where(l => l.Cells.Count > 0)
            // A visible layer with only typed tiles is more likely collision than art.
            .OrderBy(l => l.Cells.All(i => source.TypeOf(l.Layer.Gids[i]) != null)).ThenByDescending(l => l.Cells.Count).FirstOrDefault();
        return found.Layer != null || !isRequired ? found with { Cells = found.Cells ?? [] } : throw new CliError($"--like {box}: {(layer == null ? "no layer" : Text.Quote(layer))} has terrain there that ends inside the box or beside it. Put the box around a whole hill, platform, pond or patch, with a cell of what is around it");

        (HashSet<int> Cells, HashSet<uint> Around) Piece(Layer l)
        {
            var sides = BlockPainter.Around.Select(a => BlockPainter.CellsOf(box).Select(c => (X: c.X + a.X, Y: c.Y + a.Y))
                .Where(c => (c.X < box.Left || c.Y < box.Top || c.X >= box.Right || c.Y >= box.Bottom) && c.X >= 0 && c.Y >= 0 && c.X < source.Width && c.Y < source.Height).Select(c => l.Gids[c.Y * source.Width + c.X]).ToHashSet()).Where(s => s.Count > 0).ToArray();
            var inside = BlockPainter.CellsOf(box).Select(c => c.Y * source.Width + c.X).ToHashSet();
            // On a layer with gaps, terrain ends at the gaps. On one that is filled, it ends at the ground that is on most sides of the box.
            var outside = inside.Any(i => l.Gids[i] == 0) || sides.Any(s => s.Contains(0)) ? new HashSet<uint> { 0 }
                : sides.SelectMany(s => s).Distinct().Where(g => sides.Count(s => s.Contains(g)) >= Math.Min(3, sides.Length)).ToHashSet();
            var best = new HashSet<int>();
            var rest = outside.Count == 0 ? [] : inside.Where(i => !outside.Contains(l.Gids[i])).ToHashSet();
            while (rest.Count > 0)
            {
                var piece = new List<int> { rest.First() };
                rest.Remove(piece[0]);
                for (var n = 0; n < piece.Count; n++)
                    foreach (var next in new[] { piece[n] - 1, piece[n] + 1, piece[n] - source.Width, piece[n] + source.Width })
                        if ((next / source.Width == piece[n] / source.Width || next % source.Width == piece[n] % source.Width) && rest.Remove(next)) piece.Add(next);
                if (piece.Count > best.Count) best = [.. piece];
            }
            return (best, outside);
        }
    }
}
