namespace TmxCli;

/// <summary>Paints and erases terrain of any shape, with the tile that each cell needs, and fixes the terrain around it.</summary>
class TerrainPainter
{
    static readonly string[] SideNames = ["above", "", "to the right", "", "below", "", "to the left"];

    readonly TmxMap map;
    readonly TerrainTiles tiles;
    readonly TerrainDrawing drawing;
    readonly Dictionary<int, char> drawn;
    readonly uint[] old, art;
    /// <summary>The cells that no tile fits, by what they need.</summary>
    readonly Dictionary<string, List<int>> missing = [];
    /// <summary>The cells that got a tile without the inner corner.</summary>
    readonly List<int> plain = [];
    /// <summary>The cells that got a mirrored tile, since no plain one fits, with their roles.</summary>
    readonly Dictionary<int, TerrainRole> mirrored = [];
    readonly List<string> notes = [];
    readonly TerrainField before, after;

    TerrainPainter(TmxMap map, TerrainTiles tiles, TerrainDrawing drawing)
    {
        (this.map, this.tiles, this.drawing) = (map, tiles, drawing);
        drawn = drawing.Cells;
        old = map.FindLayer(tiles.Layer).Gids;
        art = [.. old];
        before = new(map.Width, map.Height, [.. old.Select(tiles.Has)], [.. old.Select(tiles.SlopeOf)], tiles);
        after = before.Copy();
    }

    public static string Paint(TmxMap map, TerrainTiles tiles, TerrainDrawing drawing, MapEditor editor)
    {
        var painter = new TerrainPainter(map, tiles, drawing);
        painter.Paint();
        return string.Join("\n", [editor.SetCells([new(tiles.Layer, painter.art)]), $"{tiles.Name} on {Text.Quote(tiles.Layer)}", .. drawing.Notes, .. painter.notes]);
    }

    void Paint()
    {
        foreach (var (i, what) in drawn) (after.Ground[i], after.Slopes[i]) = (what != '-', 0);
        after.Open(drawn.Keys, drawing.Open);
        BuildSlopes('/');
        BuildSlopes('\\');
        foreach (var loose in drawn.Keys.Where(i => after.Slopes[i] != 0).SelectMany(i => after.LooseSides(i).Select(d => (Cell: i, Side: d))).GroupBy(l => l.Side))
            throw new CliError($"these slopes need terrain {SideNames[loose.Key]}, since they are solid there; draw # or another slope next to them:\n{Rows(loose.Select(l => l.Cell))}");

        var touched = drawn.Keys.Concat(drawn.Keys.SelectMany(i => Enumerable.Range(0, 8).Select(d => after.Next(i, d)).OfType<int>())).Distinct().Order().ToArray();
        foreach (var i in touched.Where(i => after.Ground[i] && after.Slopes[i] == 0))
        {
            var need = after.NeedAt(i);
            var isDrawn = drawn.ContainsKey(i);
            var was = before.Ground[i] && before.Slopes[i] == 0 ? before.NeedAt(i) : (TerrainNeed?)null;
            if (!isDrawn && was == need && !IsApart(i, need.Role)) continue;
            var choices = tiles.For(need, out var withoutCorner, out var isMirrored);
            if (withoutCorner && choices.Count > 0) plain.Add(i);
            if (isMirrored) mirrored[i] = need.Role;
            if (choices.Any(c => c.Gid == old[i])) continue;
            if (choices.Count == 0) (missing.TryGetValue($"{need}", out var list) ? list : missing[$"{need}"] = []).Add(i);
            else art[i] = Pick(choices, i, map.Width);
        }
        if (missing.Count > 0)
            throw new CliError($"{tiles.Name} has no tile for these cells:\n{string.Join("\n", missing.Select(m => $"  {m.Key}\n{Rows(m.Value)}"))}\n" +
                $"{tiles.Remedy(missing.Keys.First())}, or draw the shape so that it isn't needed. \"tmxcli terrain --help\" explains the roles");
        foreach (var i in drawn.Keys.Where(i => after.Slopes[i] != 0)) art[i] = after.Slopes[i];
        foreach (var (i, what) in drawn)
            if (what == '-' && before.Ground[i]) art[i] = 0;

        var covered = drawn.Keys.Where(i => after.Ground[i] && old[i] != 0 && !before.Ground[i]).ToArray();
        if (covered.Length > 0) notes.Add(CellList.Replaced(map, [.. covered.Select(i => old[i])]));
        if (InFront(map, tiles.Layer, drawn.Keys.Where(i => after.Ground[i] && !before.Ground[i])) is { } front) notes.Add(front);
        if (plain.Count > 0) notes.Add($"it has no tiles for inner corners, so these got the tile without one:\n{Rows(plain)}");
        if (mirrored.Count > 0) notes.Add($"no plain tile fits here, so these got mirrored ones, {tiles.MirrorReason}:\n{string.Join("\n", mirrored.GroupBy(m => (m.Value, art[m.Key])).Select(g => $"  {map.TileName(g.Key.Item2)} for {g.Key.Value}\n{Rows(g.Select(m => m.Key))}"))}");
        var broken = touched.Where(i => !drawn.ContainsKey(i) && after.LooseSides(i).Except(before.LooseSides(i)).Any()).ToArray();
        if (broken.Length > 0) notes.Add($"these slopes were left as they are, but lost the terrain they lead to or stand on; draw them again or erase them:\n{Rows(broken)}");
        var buried = drawn.Keys.Where(i => after.Slopes[i] != 0 && after.Next(i, 0) is { } top && after.Ground[top] && after.Slopes[top] == 0).ToArray();
        if (buried.Length > 0) notes.Add($"there is terrain right above these slopes; draw - there to clear it:\n{Rows(buried)}");
    }

    /// <summary>A note on what other layers have in front of cells that became terrain, or null.</summary>
    public static string? InFront(TmxMap map, string layer, IEnumerable<int> cells)
    {
        var front = map.Layers.SkipWhile(l => l.Name != layer).Skip(1).Where(l => l.Visible && l.MovesWithMap)
            .Select(l => (l.Name, Cells: cells.Where(i => l.Gids[i] != 0).ToArray())).Where(l => l.Cells.Length > 0).ToArray();
        return front.Length == 0 ? null : $"what is on {string.Join(" and ", front.Select(l => Text.Quote(l.Name)))} stays in front of it here:\n{CellList.Rows(map, front.SelectMany(l => l.Cells))}";
    }

    /// <summary>Whether a cell beside the drawing has a tile with an edge toward a drawn cell where the terrain goes on. It can have been wrong before, as grass that was left below a platform.</summary>
    bool IsApart(int cell, TerrainRole role)
    {
        var has = tiles.RolesOf(old[cell]);
        return has.Length > 0 && new[] { 0, 2, 4, 6 }.Any(d => role.Reaches(d) && after.Next(cell, d) is { } next && drawn.ContainsKey(next) && has.All(r => !r.Reaches(d)));
    }

    /// <summary>Finds the tiles for the slopes drawn with a character. Each connected piece is one slope, from the bottom of a cell to the top of one.</summary>
    void BuildSlopes(char what)
    {
        var rises = what == '/';
        var forward = rises ? 1 : -1;
        var choices = tiles.SlopeChoices(rises).ToArray();
        var rest = drawn.Where(d => d.Value == what).Select(d => (X: d.Key % map.Width, Y: d.Key / map.Width)).ToHashSet();
        var (w, h) = (map.TileWidth, map.TileHeight);
        var close = SlopeTile.Close(w, h);
        while (rest.Count > 0)
        {
            var slope = new HashSet<(int X, int Y)>();
            var open = new Queue<(int X, int Y)>([rest.OrderBy(c => c.Y).ThenBy(c => c.X).First()]);
            while (open.TryDequeue(out var c))
                if (rest.Remove(c))
                {
                    slope.Add(c);
                    foreach (var (dx, dy) in new[] { 0, 2, 4, 6 }.Select(TerrainRole.Direction)) open.Enqueue((c.X + dx, c.Y + dy));
                }
            var start = slope.OrderByDescending(c => c.Y).ThenBy(c => c.X * forward).First();
            if (Climb(start, (0, h), 1) is { } path)
            {
                foreach (var (cell, gid) in path) after.Slopes[Index(cell)] = gid;
                continue;
            }
            var (left, right, top, bottom) = (slope.Min(c => c.X), slope.Max(c => c.X), slope.Min(c => c.Y), slope.Max(c => c.Y));
            var paths = new List<(int X, int Y)[]>();
            Measure((0, h), [(0, 0)], paths);
            var sizes = new SortedSet<(int, int)>(paths.Select(p => (p.Max(c => c.X) + 1, 1 - p.Min(c => c.Y))));
            var direction = rises ? "up to the right" : "down to the right";
            throw new CliError($"{tiles.Name} has no slope tiles that go {direction} over the {slope.Count} {what} at {left},{top}, {right - left + 1} wide and {bottom - top + 1} high. " +
                (sizes.Count == 0 ? $"It has none that go {direction} at all" : $"It has them {string.Join(", ", sizes.Select(s => $"{s.Item1} wide and {s.Item2} high"))}; draw one of those, and repeat it a cell further and higher for a longer slope") +
                $". {tiles.Remedy("slope")}");

            List<((int X, int Y) Cell, uint Gid)>? Climb((int X, int Y) cell, (double X, double Y) from, int count)
            {
                foreach (var gid in InOrder(choices.Where(c => IsClose(tiles.Slopes[c.Gid].Surface!.Value.Low, from)), Index(cell)))
                {
                    if (Leave(gid) is not var (exit, isSide, isTop)) continue;
                    if (isSide && isTop)
                    {
                        if (count == slope.Count) return [(cell, gid)];
                        continue;
                    }
                    var next = isSide ? (cell.X + forward, cell.Y) : (cell.X, cell.Y - 1);
                    if (slope.Contains(next) && Climb(next, isSide ? (0, exit.Y) : (exit.X, h), count + 1) is { } more) return [(cell, gid), .. more];
                }
                return null;
            }
        }

        bool IsClose((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) <= close && Math.Abs(a.Y - b.Y) <= close;

        // Where the surface leaves a tile, or null when it ends inside the cell.
        ((double X, double Y) Exit, bool IsSide, bool IsTop)? Leave(uint gid)
        {
            var exit = tiles.Slopes[gid].Surface!.Value.High;
            var (isSide, isTop) = (exit.X >= w - close, exit.Y <= close);
            return isSide || isTop ? (exit, isSide, isTop) : null;
        }

        // The cells of all slopes that the tiles make.
        void Measure((double X, double Y) from, (int X, int Y)[] path, List<(int X, int Y)[]> paths)
        {
            foreach (var c in choices.Where(c => IsClose(tiles.Slopes[c.Gid].Surface!.Value.Low, from)))
                if (Leave(c.Gid) is var (exit, isSide, isTop))
                {
                    if (isSide && isTop) paths.Add(path);
                    else Measure(isSide ? (0, exit.Y) : (exit.X, h), [.. path, isSide ? (path[^1].X + 1, path[^1].Y) : (path[^1].X, path[^1].Y - 1)], paths);
                }
        }
    }

    /// <summary>The tile that is there already, then the picked one, then the others.</summary>
    IEnumerable<uint> InOrder(IEnumerable<TileChoice> choices, int cell)
    {
        var all = choices.ToArray();
        return all.Length == 0 ? [] : all.Select(c => c.Gid).Where(g => g == old[cell]).Append(Pick(all, cell, map.Width)).Concat(all.Select(c => c.Gid)).Distinct();
    }

    /// <summary>Picks by weight. The same cell always gets the same tile, whatever else is painted.</summary>
    public static uint Pick(IReadOnlyList<TileChoice> choices, int cell, int width)
    {
        var hash = (ulong)(cell % width) * 0x9E3779B97F4A7C15 ^ (ulong)(cell / width) * 0xC2B2AE3D27D4EB4F;
        hash = (hash ^ hash >> 30) * 0xBF58476D1CE4E5B9;
        hash = (hash ^ hash >> 27) * 0x94D049BB133111EB;
        var at = ((hash ^ hash >> 31) >> 11) / (double)(1UL << 53) * choices.Sum(c => c.Weight);
        foreach (var c in choices)
            if ((at -= c.Weight) < 0) return c.Gid;
        return choices[0].Gid;
    }

    int Index((int X, int Y) c) => c.Y * map.Width + c.X;

    string Rows(IEnumerable<int> list) => CellList.Rows(map, [.. list]);
}
