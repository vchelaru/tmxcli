namespace TmxCli;

/// <summary>
/// A thing in a map, such as a tree, with all it is made of: cells on several layers, its collision and its objects. The ground it stands
/// on isn't part of it.
/// </summary>
class Thing
{
    readonly TmxMap map;
    readonly CellBox box;
    readonly List<string> left = [];
    /// <summary>The cells left behind that may be part of it after all.</summary>
    readonly List<(Layer Layer, List<int> Cells)> doubtful = [];

    /// <summary>Its cells by layer.</summary>
    public List<(Layer Layer, List<int> Cells)> Parts { get; } = [];
    /// <summary>The layers of its parts that have ground there too, which has to be put back when it goes.</summary>
    readonly HashSet<Layer> grounds = [];
    public MapObject[] Objects { get; }
    public bool IsEmpty => Parts.Count + Objects.Length == 0;

    /// <param name="only">The layers it is made of, or null to find out.</param>
    /// <param name="others">Layers to leave to someone else.</param>
    /// <param name="refuse">Whether to stop when the thing goes on past the box, rather than leave that layer out.</param>
    public Thing(TmxMap map, CellBox box, string[]? only, string[] others, bool refuse)
    {
        (this.map, this.box) = (map, box);
        var layers = (only == null ? map.Layers : [.. only.Select(map.FindLayer).Distinct()]).Where(l => !others.Contains(l.Name) && Filled(l).Any()).ToArray();
        var ring = BlockPainter.CellsBeside(map, box).Select(Index).ToArray();
        var collisions = layers.Where(IsCollision).ToArray();
        var elsewhere = new List<Layer>();
        var surfaces = layers.Except(collisions).Where(l => ring.Length > 0 && ring.All(i => l.Gids[i] != 0)).ToArray();

        foreach (var layer in layers.Except(collisions).Except(surfaces))
            if (only != null || layer.MovesWithMap) AddPieces(layer, only != null, refuse);
            else elsewhere.Add(layer);
        if (elsewhere.Count > 0 && Parts.Count == 0 && refuse)
            throw new CliError($"the only thing in {box} is on {string.Join(", ", elsewhere.Select(l => Text.Quote(l.Name)))}, which moves at another speed than the map, so it isn't seen at these cells in the game. Pass --layer for it anyway");
        foreach (var layer in elsewhere) Leave(layer, [], "it moves at another speed than the map", isDoubtful: true);
        // A single tile like others in the map, such as a tuft of grass beside a tree, isn't part of a bigger thing.
        foreach (var (layer, cells) in Parts.ToArray())
        {
            var loose = cells.Where(i => !Pieces(layer).Any(p => p.Count > 1 && p.Contains(i)) && Parts.SelectMany(p => p.Cells.Where(c => p.Layer != layer || c != i).Select(c => (p.Layer, Cell: c))).ToArray() is { Length: > 1 } others
                && IsElsewhereWithout(layer, i, others)).ToList();
            if (only != null || loose.Count == 0) continue;
            cells.RemoveAll(loose.Contains);
            left.Add($"{Text.Quote(layer.Name)} {loose.Count} cells: a single tile that is elsewhere in the map too");
            doubtful.Add((layer, loose));
        }
        Parts.RemoveAll(p => p.Cells.Count == 0);
        // What a tile on the ground belongs to shows where else it is: ground is also there without the thing.
        var core = Parts.SelectMany(p => p.Cells.Select(i => (p.Layer, Cell: i))).ToArray();
        // Such as the middle of a shadow, or flowers in a fence.
        var enclosed = Enclosed(core.Select(c => c.Cell).ToHashSet());
        foreach (var layer in surfaces)
        {
            var around = ring.Select(i => layer.Gids[i]).ToHashSet();
            var different = Filled(layer).Where(i => !around.Contains(layer.Gids[i])).ToList();
            var cells = different.Where(i => !IsElsewhereWithout(layer, i, core) || enclosed.Contains(i)).ToList();
            if (cells.Count > 0) { Parts.Add((layer, cells)); grounds.Add(layer); }
            var unlike = different.Except(cells).ToList();
            Leave(layer, [.. cells, .. unlike], "ground, since the layer is filled all around the box");
            if (unlike.Count == 0) continue;
            left.Add($"{Text.Quote(layer.Name)} {unlike.Count} cells: unlike the ground around the box, but elsewhere in the map without this thing:\n{string.Join("\n", CellList.Lines(map.Width, unlike).Select(l => "  " + l))}");
            doubtful.Add((layer, unlike));
        }
        var art = Parts.SelectMany(p => p.Cells).ToHashSet();
        foreach (var layer in collisions) AddCollision(layer, art, only != null);

        var inside = map.Objects.Where(o => o.Bounds is var (l, t, r, b) && l >= box.Left * map.TileWidth && r <= box.Right * map.TileWidth && t >= box.Top * map.TileHeight && b <= box.Bottom * map.TileHeight).ToArray();
        Objects = only == null ? inside : [];
        if (only != null && inside.Length > 0) left.Add($"objects {Ids(inside)}: --layer names only layers");
        if (map.Objects.Except(inside).Where(o => o.IsOn(map, box)).ToArray() is { Length: > 0 } partly) left.Add($"objects {Ids(partly)}: only partly in the box");
    }

    static string Ids(IEnumerable<MapObject> objects) => string.Join(", ", objects.Select(o => o.Id));

    int Index((int X, int Y) c) => c.Y * map.Width + c.X;
    IEnumerable<int> Cells => BlockPainter.CellsOf(box).Select(Index);
    IEnumerable<int> Filled(Layer layer) => Cells.Where(i => layer.Gids[i] != 0);

    bool IsCollision(Layer layer) => !layer.Visible || Filled(layer).All(i => map.TypeOf(layer.Gids[i]) != null);

    void Leave(Layer layer, List<int> taken, string why, bool isDoubtful = false)
    {
        if (Filled(layer).Except(taken).ToList() is not { Count: > 0 } cells) return;
        left.Add($"{Text.Quote(layer.Name)} {cells.Count} cells: {why}");
        if (isDoubtful) doubtful.Add((layer, cells));
    }

    /// <summary>The cells of the box from which every way out, up, down, left or right, goes over these cells.</summary>
    HashSet<int> Enclosed(HashSet<int> cells)
    {
        var inside = Cells.Where(i => !cells.Contains(i)).ToHashSet();
        var open = new Queue<int>(inside.Where(i => i % map.Width == box.Left || i % map.Width == box.Right - 1 || i / map.Width == box.Top || i / map.Width == box.Bottom - 1));
        while (open.TryDequeue(out var i))
            if (inside.Remove(i))
                foreach (var next in new[] { i - 1, i + 1, i - map.Width, i + map.Width }) if (inside.Contains(next)) open.Enqueue(next);
        return inside;
    }

    /// <summary>Adds what lies in the box on a layer without ground. Something that goes on past the box is cut only when the layer was named.</summary>
    void AddPieces(Layer layer, bool isNamed, bool refuse)
    {
        var cells = new List<int>();
        foreach (var piece in Pieces(layer))
        {
            if (isNamed || piece.All(IsInBox)) { cells.AddRange(piece.Where(IsInBox)); continue; }
            var bounds = CellList.Bounds(map.Width, piece);
            var whole = new CellBox(Math.Min(box.Left, bounds.Left), Math.Min(box.Top, bounds.Top), Math.Max(box.Right, bounds.Right), Math.Max(box.Bottom, bounds.Bottom));
            // Only a little bigger than the box, so a part of the thing rather than something that passes by.
            if (refuse && whole.Width <= box.Width + Math.Max(2, box.Width) && whole.Height <= box.Height + Math.Max(2, box.Height))
                throw new CliError($"the box {box} cuts through something on {Text.Quote(layer.Name)}, which goes on to {bounds}. Pass --box {whole} for all of it, or name the layers to take with --layer");
            if (refuse) cells.AddRange(TouchingPart(layer, piece));
        }
        if (cells.Count > 0) Parts.Add((layer, [.. cells.Order()]));
        Leave(layer, cells, "goes on past the box", isDoubtful: true);
    }

    /// <summary>The cells of a thing that touches something bigger on its layer, such as a tree at the edge of a forest: those with tiles that aren't beside the box, nor elsewhere without the thing.</summary>
    IEnumerable<int> TouchingPart(Layer layer, List<int> piece)
    {
        var rest = piece.Where(i => !IsInBox(i)).GroupBy(i => layer.Gids[i]).ToDictionary(g => g.Key, g => g.Count());
        // Copies of the thing can touch the same bigger one, so a tile that the rest has too can still be the thing's.
        var around = BlockPainter.CellsBeside(map, box).Select(i => layer.Gids[Index(i)]).ToHashSet();
        var inside = piece.Where(i => IsInBox(i) && !around.Contains(layer.Gids[i])).ToArray();
        var part = inside.Where(i => !rest.ContainsKey(layer.Gids[i]) || !IsElsewhereWithout(layer, i, [.. inside.Select(c => (layer, c))])).ToArray();
        // The bigger one can have a tile of its own in the box. Other copies of the thing in the map don't have it.
        if (part.Length > 0)
        {
            var copies = part.SelectMany(p => Enumerable.Range(0, layer.Gids.Length).Where(i => i != p && layer.Gids[i] == layer.Gids[p]).Select(i => (X: i % map.Width - p % map.Width, Y: i / map.Width - p / map.Width)))
                .GroupBy(o => o).Where(g => g.Count() * 2 >= part.Length).Select(g => g.Key).ToArray();
            var alone = copies.Length == 0 ? [] : part.Where(p => copies.All(o => TileAt(p, o.X, o.Y) != layer.Gids[p])).ToHashSet();
            // One copy can be of another kind, so then only what touches the bigger one is left.
            if (copies.Length > 1) part = [.. part.Where(p => !alone.Contains(p))];
            var others = new Queue<int>(piece.Except(part));
            while (others.TryDequeue(out var other))
                foreach (var (_, dx, dy) in BlockPainter.Around)
                    if (other + dy * map.Width + dx is var next && TileAt(other, dx, dy) != null && alone.Remove(next)) { part = [.. part.Where(p => p != next)]; others.Enqueue(next); }
        }
        // What the thing touches repeats its tiles. A tile beside it that doesn't is more of the thing.
        var beyond = part.SelectMany(i => BlockPainter.Around.Select(a => (X: i % map.Width + a.X, Y: i / map.Width + a.Y))).Where(c => c.X >= 0 && c.Y >= 0 && c.X < map.Width && c.Y < map.Height)
            .Select(Index).Where(i => !IsInBox(i) && rest.TryGetValue(layer.Gids[i], out var count) && count < 3).ToList();
        if (beyond.Count > 0) throw new CliError($"the box {box} cuts through something on {Text.Quote(layer.Name)}, which goes on here:\n{BlockPainter.Rows(map, beyond)}\nPass a bigger --box, or name the layers to take with --layer");
        return part;

        uint? TileAt(int cell, int dx, int dy) => (cell % map.Width + dx, cell / map.Width + dy) is var (x, y) && x >= 0 && y >= 0 && x < map.Width && y < map.Height ? layer.Gids[y * map.Width + x] : null;
    }

    /// <summary>
    /// Collision belongs to the thing when it is all in the box, or where the thing's art is. A wall that goes through the box from one
    /// side to the other is only behind the thing.
    /// </summary>
    void AddCollision(Layer layer, HashSet<int> art, bool isNamed)
    {
        var cells = Pieces(layer).SelectMany(p => isNamed || p.All(IsInBox) ? p.Where(IsInBox) : p.Where(i => IsInBox(i) && art.Contains(i) && !GoesThrough(layer, i))).Order().ToList();
        if (cells.Count > 0) Parts.Add((layer, cells));
        Leave(layer, cells, "goes on past the box", isDoubtful: true);
    }

    /// <summary>Whether a layer's cells go on through the box from one side to the other at a cell.</summary>
    bool GoesThrough(Layer layer, int cell)
    {
        return (Leaves(-1, 0) && Leaves(1, 0)) || (Leaves(0, -1) && Leaves(0, 1));

        bool Leaves(int dx, int dy)
        {
            for (var (x, y) = (cell % map.Width, cell / map.Width); x >= 0 && y >= 0 && x < map.Width && y < map.Height && layer.Gids[y * map.Width + x] != 0; (x, y) = (x + dx, y + dy))
                if (!IsInBox(y * map.Width + x)) return true;
            return false;
        }
    }

    bool IsInBox(int i) => i % map.Width is var x && i / map.Width is var y && x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    /// <summary>The groups of cells that touch each other, corners included, of which some are in the box.</summary>
    IEnumerable<List<int>> Pieces(Layer layer)
    {
        var seen = new HashSet<int>();
        foreach (var start in Filled(layer))
        {
            if (!seen.Add(start)) continue;
            var piece = new List<int> { start };
            for (var n = 0; n < piece.Count; n++)
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                        if ((piece[n] % map.Width + dx, piece[n] / map.Width + dy) is var (x, y) && x >= 0 && y >= 0 && x < map.Width && y < map.Height
                            && layer.Gids[y * map.Width + x] != 0 && seen.Add(y * map.Width + x)) piece.Add(y * map.Width + x);
            yield return piece;
        }
    }

    /// <summary>Whether a tile is also somewhere where most of the thing's other cells aren't around it.</summary>
    bool IsElsewhereWithout(Layer layer, int cell, (Layer Layer, int Cell)[] core)
    {
        if (core.Length == 0) return false;
        for (var other = 0; other < layer.Gids.Length; other++)
        {
            if (layer.Gids[other] != layer.Gids[cell] || IsInBox(other)) continue;
            var (dx, dy) = (other % map.Width - cell % map.Width, other / map.Width - cell / map.Width);
            var same = core.Count(c => c.Cell % map.Width + dx is var x && c.Cell / map.Width + dy is var y && x >= 0 && y >= 0 && x < map.Width && y < map.Height && c.Layer.Gids[y * map.Width + x] == c.Layer.Gids[c.Cell]);
            if (same * 2 < core.Length) return true;
        }
        return false;
    }

    public string Contents => string.Join(", ", Parts.Select(p => $"{Text.Quote(p.Layer.Name)} {p.Cells.Count} cells").Concat(Objects.Length > 0 ? [$"objects {Ids(Objects)}"] : []));

    /// <summary>What to print: what was taken and what was left where it is.</summary>
    /// <param name="command">The command that takes it, for one that takes the rest.</param>
    public IEnumerable<string> Describe(string command, int toX, int toY)
    {
        yield return $"took from {box}: {Contents}";
        if (left.Count > 0) yield return $"left there:\n{Left}";
        if (doubtful.Count > 0) yield return Rest("if some of that belongs to it", command, toX, toY);
    }

    string Left => string.Join("\n", left.Select(l => "  " + l));

    /// <summary>What to say when nothing in the box is a thing: why, by layer, and how to take it anyway.</summary>
    public CliError Nothing(string command, int toX, int toY) => new($"nothing stands out from the ground in {box}{(left.Count > 0 ? $":\n{Left}" : ", which is empty")}{(doubtful.Count > 0 ? "\n" + Rest("to take it anyway", command, toX, toY) : "")}");

    string Rest(string when, string command, int toX, int toY)
    {
        var bounds = CellList.Bounds(map.Width, [.. doubtful.SelectMany(d => d.Cells)]);
        return $"{when}: {command} {string.Join(" ", doubtful.Select(d => d.Layer.Name).Distinct().Select(n => $"--layer {Text.Quote(n)}"))} --box {bounds} --to {toX + bounds.Left - box.Left},{toY + bounds.Top - box.Top}";
    }

    /// <summary>Takes its cells out of the map and puts back what belongs under them.</summary>
    /// <param name="under">The map as it was without the thing, or null.</param>
    public IEnumerable<string> TakeAway(Func<string, uint[]> cellsOf, TmxMap? under)
    {
        var guessed = new List<string>();
        foreach (var (layer, cells) in Parts)
        {
            var target = cellsOf(layer.Name);
            var old = under?.FindLayer(layer.Name).Gids;
            var taken = cells.ToHashSet();
            var unsure = new List<int>();
            foreach (var i in cells) target[i] = old != null ? map.Convert(under!, old[i]) : grounds.Contains(layer) ? GroundAt(layer, i, taken, unsure) : 0;
            if (unsure.Count > 0) guessed.Add($"{Text.Quote(layer.Name)}: the ground differs on the sides here, so what was put back is a guess; check it:\n{BlockPainter.Rows(map, unsure)}");
        }
        return guessed;
    }

    /// <summary>Gives ground that is solid elsewhere in the map its collision back, after all that stood on it is gone.</summary>
    public void PutCollisionBack(Func<string, uint[]> cellsOf)
    {
        var terrain = new Terrain(map, new Collision(map, CollisionRule.For(map.File, null).Engine, []));
        foreach (var (layer, cells) in Parts.Where(p => IsCollision(p.Layer)))
            foreach (var i in cells)
                if (terrain.ArtLayers.Select(l => (Layer: l, Tile: cellsOf(l.Name)[i])).LastOrDefault(t => t.Tile != 0) is ({ } top, var tile) && terrain.IsTerrain(top, tile)) cellsOf(layer.Name)[i] = terrain.UsualOn(layer, top, tile);
    }

    /// <summary>The ground on both sides of the thing, or the most common around it.</summary>
    uint GroundAt(Layer layer, int cell, HashSet<int> taken, List<int> unsure)
    {
        var (row, column) = (new[] { Next(-1, 0), Next(1, 0) }, new[] { Next(0, -1), Next(0, 1) });
        foreach (var pair in new[] { row, column })
            if (pair[0] != null && pair[0] == pair[1]) return pair[0]!.Value;
        unsure.Add(cell);
        return row.Concat(column).OfType<uint>().GroupBy(g => g).MaxBy(g => g.Count())?.Key ?? 0;

        uint? Next(int dx, int dy)
        {
            var (x, y) = (cell % map.Width + dx, cell / map.Width + dy);
            while (x >= 0 && y >= 0 && x < map.Width && y < map.Height && taken.Contains(y * map.Width + x)) (x, y) = (x + dx, y + dy);
            return x >= 0 && y >= 0 && x < map.Width && y < map.Height ? layer.Gids[y * map.Width + x] : null;
        }
    }

    /// <summary>Puts its cells in a map, which can be another one, with the box's top left corner at a cell.</summary>
    public IEnumerable<string> Put(TmxMap target, Func<string, uint[]> cellsOf, int toX, int toY)
    {
        var replaced = new List<string>();
        foreach (var (layer, cells) in Parts)
        {
            var (gids, over) = (cellsOf(layer.Name), 0);
            foreach (var i in cells)
            {
                var at = (toY + i / map.Width - box.Top) * target.Width + toX + i % map.Width - box.Left;
                if (gids[at] != 0) over++;
                gids[at] = target.Convert(map, layer.Gids[i]);
            }
            if (over > 0 && !grounds.Contains(layer)) replaced.Add($"{Text.Quote(layer.Name)} {over} cells");
        }
        return replaced.Count == 0 ? [] : [$"replaced what was in the new place: {string.Join(", ", replaced)}"];
    }
}
