namespace TmxCli;

/// <summary>
/// An example of terrain that isn't a rectangle, such as a pond or a patch of sand. Which tile goes where is told by the sides where the
/// patch ends and the inner corners, not by the row and column in its box.
/// </summary>
class PatchExample
{
    readonly CellBox box;
    public string ArtLayer { get; }
    /// <summary>The smallest box around it.</summary>
    public CellBox Bounds { get; }

    /// <param name="Role">Where the patch ends around the cell.</param>
    /// <param name="Around">The roles of the eight cells around it, or null outside the patch.</param>
    /// <param name="Tiles">Its tile on each layer; the first is the art.</param>
    public record Cell(PatchRole Role, PatchRole?[] Around, uint[] Tiles);

    public List<Cell> Cells { get; } = [];
    /// <summary>The layers it is painted on. The first has the art.</summary>
    public string[] Layers { get; }
    public HashSet<uint> Tiles => [.. Cells.Select(c => c.Tiles[0])];

    PatchExample(TmxMap source, CellBox box, TmxMap target, Layer art, HashSet<(int X, int Y)> patch, string? toLayer)
    {
        (this.box, ArtLayer) = (box, art.Name);
        Bounds = CellList.Bounds(source.Width, [.. patch.Select(c => c.Y * source.Width + c.X)]);
        var collision = source.Layers.Where(l => l != art && patch.All(c => At(l, c) is var g && (g == 0 || !l.Visible || source.TypeOf(g) != null)) && patch.Count(c => At(l, c) != 0) * 2 >= patch.Count).ToArray();
        Layers = [toLayer ?? art.Name, .. collision.Select(l => l.Name)];
        foreach (var c in patch.OrderBy(c => c.Y).ThenBy(c => c.X))
            Cells.Add(new(RoleAt(c), [.. PatchRole.Around.Select(d => (X: c.X + d.X, Y: c.Y + d.Y)).Select(n => patch.Contains(n) ? RoleAt(n) : (PatchRole?)null)],
                [.. collision.Prepend(art).Select(l => target.Convert(source, At(l, c)))]));

        uint At(Layer l, (int X, int Y) c) => l.Gids[c.Y * source.Width + c.X];
        // It goes on past the map.
        PatchRole RoleAt((int X, int Y) c) => PatchRole.Of((dx, dy) => patch.Contains((c.X + dx, c.Y + dy)) || c.X + dx < 0 || c.Y + dy < 0 || c.X + dx >= source.Width || c.Y + dy >= source.Height);
    }

    /// <summary>The patch in a box, or null when what is there is a rectangle or nothing.</summary>
    /// <param name="layer">The layer with the art, or null to find it.</param>
    public static PatchExample? Find(TmxMap source, CellBox box, TmxMap target, string? layer, string? toLayer, bool allowRectangle = false)
    {
        var found = source.Layers.Where(l => layer != null ? l.Name == layer : l.Visible).Select(l => (Layer: l, Patch: PatchIn(l))).Where(p => p.Patch.Count > 0).OrderByDescending(p => p.Patch.Count).FirstOrDefault();
        return found.Patch == null || (!allowRectangle && found.Patch.Count == box.Width * box.Height) ? null : new(source, box, target, found.Layer, found.Patch, toLayer);

        HashSet<(int X, int Y)> PatchIn(Layer l)
        {
            // What is beyond the box on most sides is outside the patch. A side can have something else, such as a road.
            var sides = BlockPainter.Around.Select(a => BlockPainter.CellsOf(box).Select(c => (X: c.X + a.X, Y: c.Y + a.Y))
                .Where(c => (c.X < box.Left || c.Y < box.Top || c.X >= box.Right || c.Y >= box.Bottom) && c.X >= 0 && c.Y >= 0 && c.X < source.Width && c.Y < source.Height).Select(At).ToHashSet()).Where(s => s.Count > 0).ToArray();
            var outside = sides.SelectMany(s => s).Distinct().Where(g => sides.Count(s => s.Contains(g)) >= Math.Min(3, sides.Length)).ToHashSet();
            if (outside.Count == 0) return [];
            var beyond = Grow(BlockPainter.CellsOf(box).Where(c => (c.X == box.Left || c.Y == box.Top || c.X == box.Right - 1 || c.Y == box.Bottom - 1) && outside.Contains(At(c))), c => outside.Contains(At(c)));
            // Something small beside the patch, such as a tuft of grass, isn't part of it.
            var patch = new HashSet<(int X, int Y)>();
            var rest = BlockPainter.CellsOf(box).Where(c => !beyond.Contains(c) && At(c) != 0).ToHashSet();
            while (rest.Count > 0)
            {
                var piece = Grow([rest.First()], rest.Contains);
                rest.ExceptWith(piece);
                if (piece.Count > patch.Count) patch = piece;
            }
            // The box cuts through something bigger if most of the patch goes on at a side.
            return BlockPainter.Around.Any(a => patch.Where(c => (a.X < 0 && c.X == box.Left) || (a.X > 0 && c.X == box.Right - 1) || (a.Y < 0 && c.Y == box.Top) || (a.Y > 0 && c.Y == box.Bottom - 1))
                .Select(c => (X: c.X + a.X, Y: c.Y + a.Y)).Where(c => c.X >= 0 && c.Y >= 0 && c.X < source.Width && c.Y < source.Height).ToArray() is { Length: > 0 } next
                && next.Count(c => At(c) is not 0 and var g && !outside.Contains(g)) * 2 > next.Length) ? [] : patch;

            uint At((int X, int Y) c) => l.Gids[c.Y * source.Width + c.X];
        }

        HashSet<(int X, int Y)> Grow(IEnumerable<(int X, int Y)> from, Func<(int X, int Y), bool> isPart)
        {
            var all = from.ToHashSet();
            var open = new Queue<(int X, int Y)>(all);
            while (open.TryDequeue(out var c))
                foreach (var (_, dx, dy) in BlockPainter.Around)
                    if ((c.X + dx, c.Y + dy) is var n && n.Item1 >= box.Left && n.Item2 >= box.Top && n.Item1 < box.Right && n.Item2 < box.Bottom && isPart(n) && all.Add(n)) open.Enqueue(n);
            return all;
        }
    }

    public override string ToString() => $"patch in {box}: art from {Text.Quote(ArtLayer)}" + (Layers.Length > 1 ? $", collision from {string.Join(", ", Layers.Skip(1).Select(Text.Quote))}" : ", no collision layer");
}

/// <summary>The sides where terrain ends at a cell, and the inner corners: a corner where both sides go on but the cell between them doesn't.</summary>
readonly record struct PatchRole(int Bits)
{
    /// <summary>The four sides and then the four corners.</summary>
    public static readonly (int X, int Y)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)];
    static readonly string[] Names = ["left", "right", "top", "bottom", "top left", "top right", "bottom left", "bottom right"];

    public static PatchRole Of(Func<int, int, bool> isPatch)
    {
        var bits = 0;
        for (var i = 0; i < 8; i++)
            if (Around[i] is var (x, y) && !isPatch(x, y) && (i < 4 || (isPatch(x, 0) && isPatch(0, y)))) bits |= 1 << i;
        return new(bits);
    }

    public PatchRole WithoutInnerCorners => new(Bits & 15);

    public override string ToString()
    {
        var bits = Bits;
        var sides = string.Join(" and ", Enumerable.Range(0, 4).Where(i => (bits & 1 << i) != 0).Select(i => Names[i]));
        var corners = string.Join(" and ", Enumerable.Range(4, 4).Where(i => (bits & 1 << i) != 0).Select(i => Names[i]));
        return bits == 0 ? "inside, with no edges" : (sides == "" ? "" : $"its edge at the {sides}") + (sides != "" && corners != "" ? ", " : "") + (corners == "" ? "" : $"an inner corner at the {corners}");
    }
}

/// <summary>Paints a box with terrain like that of a patch, and fixes the terrain of the same kind that it joins.</summary>
static class PatchPainter
{
    public static string Paint(TmxMap map, TmxMap source, PatchExample[] examples, CellBox box, Sides open, bool join, MapEditor editor)
    {
        var layer = examples[0].Layers[0];
        if (examples.FirstOrDefault(e => e.Layers[0] != layer) is { } other)
            throw new CliError($"the examples are on different layers, {Text.Quote(layer)} and {Text.Quote(other.Layers[0])}; pass --to-layer <name>, the layer to paint on");
        var before = map.FindLayer(layer).Gids;
        var tiles = examples.SelectMany(e => e.Tiles).ToHashSet();
        var cells = examples.SelectMany(e => e.Layers).Distinct().ToDictionary(n => n, n => map.FindLayer(n).Gids.ToArray());
        var beside = !join ? [] : (from y in Enumerable.Range(box.Top - 1, box.Height + 2) from x in Enumerable.Range(box.Left - 1, box.Width + 2)
                                   where !IsInBox(x, y) && IsInMap(x, y) && tiles.Contains(before[y * map.Width + x]) select (X: x, Y: y)).ToArray();

        var missing = new Dictionary<PatchRole, List<int>>();
        var (plain, unknown) = (new List<int>(), new List<int>());
        foreach (var c in BlockPainter.CellsOf(box)) Set(c, RoleAt(c, IsPatch), isNew: true);
        foreach (var c in beside)
            if (RoleAt(c, IsPatch) is var role && role != RoleAt(c, WasPatch)) Set(c, role, isNew: false);
        if (missing.Count > 0)
            throw new CliError($"the example has no tile for these cells:\n{string.Join("\n", missing.Select(m => $"  {m.Key}\n{BlockPainter.Rows(map, m.Value)}"))}\n{Suggest([.. missing.Keys])}");

        var output = new List<string> { editor.SetCells(cells) };
        output.AddRange(examples.Select(e => $"{e}"));
        var covered = BlockPainter.CellsOf(box).GroupBy(c => before[c.Y * map.Width + c.X]).Count(g => g.Key != 0 && !tiles.Contains(g.Key));
        if (covered > 1) output.Add($"replaced {covered} kinds of other tiles on {Text.Quote(layer)}");
        if (plain.Count > 0) output.Add($"no example has these inner corners, so they got the tile without; add a --like that has them:\n{BlockPainter.Rows(map, plain)}");
        if (unknown.Count > 0) output.Add($"left as they are beside the box, since no example has their tile now that the terrain goes on; add a --like that has it, or use --no-join:\n{BlockPainter.Rows(map, unknown)}");
        return string.Join("\n", output);

        bool IsInMap(int x, int y) => x >= 0 && y >= 0 && x < map.Width && y < map.Height;
        bool IsInBox(int x, int y) => x >= box.Left && y >= box.Top && x < box.Right && y < box.Bottom;
        bool WasPatch(int x, int y) => !IsInMap(x, y) || tiles.Contains(before[y * map.Width + x]);
        bool IsPatch(int x, int y)
        {
            var beyond = (x < box.Left ? Sides.Left : 0) | (x >= box.Right ? Sides.Right : 0) | (y < box.Top ? Sides.Top : 0) | (y >= box.Bottom ? Sides.Bottom : 0);
            return (beyond & ~open) == 0 || (join && WasPatch(x, y));
        }
        static PatchRole RoleAt((int X, int Y) c, Func<int, int, bool> isPatch) => PatchRole.Of((dx, dy) => isPatch(c.X + dx, c.Y + dy));

        void Set((int X, int Y) c, PatchRole role, bool isNew)
        {
            var i = c.Y * map.Width + c.X;
            var found = Best(role);
            if (found == null && Best(role.WithoutInnerCorners) is { } without) { found = without; plain.Add(i); }
            if (found is not var (example, cell))
            {
                if (isNew) (missing.TryGetValue(role, out var list) ? list : missing[role] = []).Add(i); else unknown.Add(i);
                return;
            }
            foreach (var (name, tile) in example.Layers.Zip(cell.Tiles)) cells[name][i] = tile;

            // Several tiles can have the role. The one whose neighbors are most like those here fits best.
            (PatchExample Example, PatchExample.Cell Cell)? Best(PatchRole wanted)
            {
                var around = PatchRole.Around.Select(d => IsPatch(c.X + d.X, c.Y + d.Y) ? RoleAt((c.X + d.X, c.Y + d.Y), IsPatch) : (PatchRole?)null).ToArray();
                return examples.SelectMany(e => e.Cells.Where(p => p.Role == wanted).Select(p => ((PatchExample, PatchExample.Cell)?)(e, p)))
                    .MaxBy(p => p!.Value.Item2.Around.Zip(around).Select((n, at) => n.First == n.Second ? at < 4 ? 3 : 1 : 0).Sum());
            }
        }

        // Another patch of the same terrain that has the tiles.
        string Suggest(PatchRole[] needed)
        {
            var name = examples[0].ArtLayer;
            var gids = source.FindLayer(name).Gids;
            var known = new HashSet<int>();
            var hits = new List<(CellBox Box, PatchRole[] Has)>();
            var own = examples.SelectMany(e => e.Cells).Select(p => p.Tiles[0]).ToHashSet();
            for (var start = 0; start < gids.Length; start++)
            {
                if (gids[start] == 0 || !own.Contains(map.Convert(source, gids[start])) || !known.Add(start)) continue;
                var piece = new List<int> { start };
                for (var n = 0; n < piece.Count; n++)
                    foreach (var (dx, dy) in PatchRole.Around)
                        if ((piece[n] % source.Width + dx, piece[n] / source.Width + dy) is var (x, y) && x >= 0 && y >= 0 && x < source.Width && y < source.Height
                            && gids[y * source.Width + x] != 0 && own.Contains(map.Convert(source, gids[y * source.Width + x])) && known.Add(y * source.Width + x)) piece.Add(y * source.Width + x);
                var bounds = CellList.Bounds(source.Width, piece);
                // Tiles that the example lacks can be around those it has.
                for (var more = 0; more <= 4; more++)
                {
                    var wide = new CellBox(Math.Max(0, bounds.Left - more), Math.Max(0, bounds.Top - more), Math.Min(source.Width, bounds.Right + more), Math.Min(source.Height, bounds.Bottom + more));
                    if (PatchExample.Find(source, wide, map, name, layer, allowRectangle: true) is not { Bounds: var tried }) continue;
                    if (PatchExample.Find(source, tried, map, name, layer, allowRectangle: true) is { } patch && needed.Where(r => patch.Cells.Any(p => p.Role == r)).ToArray() is { Length: > 0 } has) { hits.Add((tried, has)); break; }
                }
            }
            // As few as have everything.
            var (rest, chosen) = (needed.ToHashSet(), new List<CellBox>());
            while (rest.Count > 0 && hits.OrderByDescending(h => h.Has.Count(rest.Contains)).FirstOrDefault() is { Has: not null } hit && hit.Has.Any(rest.Contains)) { rest.ExceptWith(hit.Has); chosen.Add(hit.Box); }
            var likes = string.Join(" ", chosen.Select(b => $"--like {b}"));
            return chosen.Count == 0 ? $"No other patch in {source.File} has them either. Paint a box of another size, or give a --like from another map with --from"
                : rest.Count == 0 ? $"Add {likes}, which {(chosen.Count == 1 ? "has" : "have")} them" : $"Add {likes}, which {(chosen.Count == 1 ? "has" : "have")} some of them. No patch in {source.File} has: {string.Join("; ", rest)}";
        }
    }
}
