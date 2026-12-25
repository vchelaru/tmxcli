namespace TmxCli.Commands;

static class DiffCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("diff", argv, 2, "box to mirror layers", "collision");
        var (a, b) = (new TmxMap(args.Positional[0]), new TmxMap(args.Positional[1]));
        if (!args.Has("box") && (args.Has("to") || args.Has("mirror"))) throw new CliError("--to and --mirror need --box, the area to compare");
        if (args.Has("layers") && !args.Has("collision")) throw new CliError("--layers says whose collision counts, so it needs --collision");
        if (!args.Has("box") && (a.Width != b.Width || a.Height != b.Height)) throw new CliError($"the maps differ in size: {a.Width}x{a.Height} and {b.Width}x{b.Height}");

        var box = args.Get("box") is { } area ? CellBox.Parse(a, area) : a.Whole;
        var (toX, toY) = args.Get("to") is { } to ? CellBox.ParsePair(to) : (box.Left, box.Top);
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(b);
        var mirror = Mirror.Parse(args.Get("mirror"));
        // The index of each cell of b and of the cell of a it is compared with.
        var cells = (from y in Enumerable.Range(0, box.Height) from x in Enumerable.Range(0, box.Width)
                     select (A: mirror.CellIn(box, x, y) is var (fromX, fromY) ? fromY * a.Width + fromX : 0, B: (toY + y) * b.Width + toX + x)).ToArray();

        var output = args.Has("collision") ? CompareCollision(a, b, cells, mirror, args.Get("layers") ?? "") : CompareTiles(a, b, cells, mirror);
        return output.Count == 0 ? args.Has("collision") ? "the collision is the same" : "all cells are the same" : string.Join("\n", output);
    }

    static List<string> CompareTiles(TmxMap a, TmxMap b, (int A, int B)[] cells, Mirror mirror)
    {
        // Layers are matched by name, so a name used twice is an error.
        foreach (var map in new[] { a, b }) foreach (var layer in map.Layers) map.FindLayer(layer.Name);
        var isSame = mirror == default ? null : new MirroredTiles(a, b);

        var output = new List<string>();
        foreach (var layer in a.Layers)
        {
            if (b.Layers.FirstOrDefault(l => l.Name == layer.Name) is not { } other) { output.Add($"{Text.Quote(layer.Name)} only in {a.File}"); continue; }
            AddChanges(output, Text.Quote(layer.Name), b.Width, cells.Select(c => (Cell: c.B, Old: mirror.Tile(layer.Gids[c.A]), New: other.Gids[c.B]))
                .Select(c => (c.Cell, Old: a.TileName(c.Old), New: b.TileName(c.New), Same: isSame?.Match(c.Old, c.New) == true))
                .Where(c => c.Old != c.New && !c.Same).Select(c => (c.Cell, $"{c.Old} -> {c.New}")));
        }
        foreach (var layer in b.Layers)
            if (!a.Layers.Any(l => l.Name == layer.Name)) output.Add($"{Text.Quote(layer.Name)} only in {b.File}");
        return output;
    }

    static List<string> CompareCollision(TmxMap a, TmxMap b, (int A, int B)[] cells, Mirror mirror, string layers)
    {
        var (shapesA, shapesB) = (ShapesOf(a), ShapesOf(b));
        var output = new List<string>();
        AddChanges(output, "collision", b.Width, cells
            .Select(c => (Cell: c.B, Old: CollisionArea.Of(a, shapesA[c.A].Select(s => mirror.Shape(s, a))), New: CollisionArea.Of(b, shapesB[c.B])))
            .Where(c => !c.Old.IsSameAs(c.New)).Select(c => (c.Cell, $"{c.Old} -> {c.New}{(c.Old.ToString() == c.New.ToString() ? " (another shape)" : "")}")));
        return output;

        CollisionShape[][] ShapesOf(TmxMap map) => new Collision(map).Of(new LayerView([], [.. map.Layers.Select(l => new CollisionLayer(l, false))]).Change(map, layers).Collision);
    }

    static void AddChanges(List<string> output, string name, int mapWidth, IEnumerable<(int Cell, string Change)> all)
    {
        var changes = all.ToArray();
        if (changes.Length == 0) return;
        output.Add($"{name} {changes.Length} cells differ, bounds {CellList.Bounds(mapWidth, [.. changes.Select(c => c.Cell)])}");
        foreach (var kind in changes.GroupBy(c => c.Change, c => c.Cell))
        {
            output.Add($" {kind.Key} x{kind.Count()}");
            output.AddRange(CellList.Lines(mapWidth, [.. kind]));
        }
    }

    /// <summary>
    /// Whether a tile with other flips is still the same thing, as a plain floor tile is when mirrored: it has the same collision,
    /// or it has none and looks the same.
    /// </summary>
    class MirroredTiles(TmxMap a, TmxMap b)
    {
        readonly Canvas canvasA = new(a, new(0, 0, 1, 1)), canvasB = new(b, new(0, 0, 1, 1));
        readonly Collision collisionA = new(a), collisionB = new(b);
        readonly Dictionary<(uint, uint), bool> known = [];

        public bool Match(uint tileA, uint tileB)
        {
            if (tileA == 0 || tileB == 0 || a.TileName(Gid.WithoutFlips(tileA)) != b.TileName(Gid.WithoutFlips(tileB))) return false;
            if (known.TryGetValue((tileA, tileB), out var same)) return same;
            var (areaA, areaB) = (CollisionArea.Of(a, collisionA.Of(tileA)), CollisionArea.Of(b, collisionB.Of(tileB)));
            return known[(tileA, tileB)] = areaA.IsEmpty && areaB.IsEmpty ? canvasA.ArtOf(tileA).AsSpan().SequenceEqual(canvasB.ArtOf(tileB)) : areaA.IsSameAs(areaB);
        }
    }
}
