namespace TmxCli;

[Flags]
enum Sides { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

/// <summary>
/// The rows or the columns of an example block: its first line has one edge, its last the other, and those between have none.
/// </summary>
class BlockAxis(int count, Func<int, int, bool> isSameLine)
{
    /// <summary>An outer line that looks like the one beside it has no edge, as the bottom of a hill that stands in the ground.</summary>
    readonly bool openStart = count > 1 && isSameLine(0, 1), openEnd = count > 1 && isSameLine(count - 1, count - 2);

    public bool HasStartEdge(int line) => line == 0 && !openStart;
    public bool HasEndEdge(int line) => line == count - 1 && !openEnd;

    /// <summary>The line to use for a cell with these edges, or null when the example has none.</summary>
    /// <param name="place">Which of the lines without edges to take, counted around when there are fewer.</param>
    public int? Line(bool startEdge, bool endEdge, int place) => (startEdge, endEdge) switch
    {
        (true, true) => count == 1 || openEnd ? 0 : openStart ? count - 1 : null,
        _ when count == 1 => null,
        (true, false) => 0,
        (false, true) => count - 1,
        _ => count > 2 ? 1 + (place % (count - 2) + count - 2) % (count - 2) : openStart ? 0 : null,
    };
}

/// <summary>A block of terrain in a map that others are painted like: the tiles of its edges, corners and inside on each of its layers.</summary>
class BlockExample
{
    readonly CellBox box;
    /// <summary>The layers it is made of, by the name of the layer they are painted on, with the box's cells row by row. The first has the art.</summary>
    public (string Layer, uint[] Cells)[] Layers { get; }
    public string ArtLayer { get; }
    /// <summary>Layers with something in the box that isn't part of the block.</summary>
    public string[] Unused { get; }
    /// <summary>What was taken for a part of other terrain, for the output.</summary>
    public List<string> Stray { get; } = [];
    /// <summary>Whether it has collision of its own and isn't drawn on ground that goes on around it, as a hill or platform.</summary>
    public bool IsSolidGround { get; }
    public BlockAxis Columns { get; }
    public BlockAxis Rows { get; }
    public int Width => box.Width;

    /// <param name="target">The map to paint on, whose tile numbers are used.</param>
    /// <param name="only">The layers it is made of, or null to find out.</param>
    /// <param name="artLayer">The layer to paint the art on instead of the one it is on.</param>
    /// <param name="isWhole">Whether it stays as it is, with all that is in the box.</param>
    public BlockExample(TmxMap source, CellBox box, TmxMap target, string[]? only, string? artLayer, bool isWhole = false)
    {
        this.box = box;
        var filled = source.Layers.Where(l => CellsOf(l).All(g => g != 0)).ToArray();
        Layer? art;
        Layer[] others;
        if (only != null)
        {
            var named = source.Layers.Where(only.Select(source.FindLayer).Contains).ToArray();
            art = named.LastOrDefault(l => filled.Contains(l) && !IsCollision(l)) ?? named.LastOrDefault(filled.Contains);
            others = [.. named.Where(l => l != art)];
        }
        else
        {
            // A background can end at a side by chance, so the layer that ends at the most sides has the art.
            art = filled.Where(l => l.MovesWithMap && EndingSides(l) != 0).OrderBy(l => l.Visible).ThenBy(l => int.PopCount((int)EndingSides(l))).ThenBy(l => !IsCollision(l)).LastOrDefault();
            // One-way collision is only in the top row. A layer that goes on past the box isn't part of the block.
            others = [.. source.Layers.Where(l => l != art && IsCollision(l) && (EndingSides(l).HasFlag(Sides.Top) || (filled.Contains(l) && EndingSides(l) != 0)))];
        }
        if (art == null)
            throw new CliError($"{source.File}: no layer has a block that fills {box}. The box must fit its outer edges exactly; \"tmxcli render --ids --box\" shows the cells");
        ArtLayer = art.Name;
        IsSolidGround = others.Length > 0 && BlockPainter.CellsBeside(source, box).Any(c => art.Gids[c.Y * source.Width + c.X] == 0);
        Layers = [.. others.Prepend(art).Select(l => (l == art ? artLayer ?? l.Name : l.Name, CellsOf(l).Select(g => target.Convert(source, g)).ToArray()))];
        if (!isWhole)
            foreach (var (l, (layer, cells)) in Layers.Index().Skip(1).Where(l => IsCollision(others[l.Index - 1])))
            {
                var stray = StrayOf(others[l - 1], cells);
                if (stray.Length > 0) Stray.Add($"left out of {box}, since it goes on from beside it and most of the block has none there: collision on {Text.Quote(layer)}\n{string.Join("\n", CellList.Lines(source.Width, [.. stray.Select(i => (box.Top + i / box.Width) * source.Width + box.Left + i % box.Width)]))}");
                foreach (var i in stray) cells[i] = 0;
            }
        if (Layers.GroupBy(l => l.Layer).Any(g => g.Count() > 1)) throw new CliError($"--to-layer {artLayer} already gets another part of the block");
        Unused = [.. source.Layers.Where(l => l != art && !others.Contains(l) && CellsOf(l).Any(g => g != 0)).Select(l => l.Name)];
        Columns = new(box.Width, (a, b) => Enumerable.Range(0, box.Height).All(row => Layers.All(l => l.Cells[row * box.Width + a] == l.Cells[row * box.Width + b])));
        Rows = new(box.Height, (a, b) => Enumerable.Range(0, box.Width).All(column => Layers.All(l => l.Cells[a * box.Width + column] == l.Cells[b * box.Width + column])));

        // Collision of other terrain that reaches into the box, such as a ledge beside the block: in a side or the inside where most cells have
        // none, connected with collision outside the box and not with the block's top.
        int[] StrayOf(Layer layer, uint[] cells)
        {
            var few = Enumerable.Range(box.Width, cells.Length - box.Width).GroupBy(i => i % box.Width == 0 ? 0 : i % box.Width == box.Width - 1 ? 1 : i / box.Width == box.Height - 1 ? 2 : 3)
                .Where(part => part.Count(i => cells[i] != 0) * 2 < part.Count()).SelectMany(part => part.Where(i => cells[i] != 0)).ToHashSet();
            var (stray, seen) = (new List<int>(), new HashSet<int>());
            foreach (var first in few)
            {
                var (piece, open, isOutside) = (new List<int>(), new Queue<int>([first]), false);
                while (open.TryDequeue(out var i))
                {
                    if (!seen.Add(i)) continue;
                    piece.Add(i);
                    foreach (var (_, dx, dy) in BlockPainter.Around)
                    {
                        var (x, y) = (i % box.Width + dx, i / box.Width + dy);
                        if (x >= 0 && y >= 0 && x < box.Width && y < box.Height) { if (cells[y * box.Width + x] != 0) open.Enqueue(y * box.Width + x); }
                        else if (box.Left + x is >= 0 and var column && column < source.Width && box.Top + y is >= 0 and var row && row < source.Height) isOutside |= layer.Gids[row * source.Width + column] != 0;
                    }
                }
                if (isOutside && piece.All(few.Contains)) stray.AddRange(piece);
            }
            return [.. stray.Order()];
        }

        IEnumerable<uint> CellsOf(Layer layer) => from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width) select layer.Gids[y * source.Width + x];

        // The game's collision layers are hidden, or hold only tiles with a type.
        bool IsCollision(Layer layer) => !layer.Visible || CellsOf(layer).All(g => g == 0 || source.TypeOf(g) != null);

        // The sides of the box where the layer has tiles all along that are different from those beyond.
        Sides EndingSides(Layer layer)
        {
            Sides sides = 0;
            foreach (var (side, dx, dy) in BlockPainter.Around)
            {
                var line = from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width)
                           where x + dx < box.Left || x + dx >= box.Right || y + dy < box.Top || y + dy >= box.Bottom select (x, y);
                // The map's border tells nothing about a layer that fills the box, which may be a background.
                if (line.All(c => At(c.x, c.y) is not 0 and var tile && (At(c.x + dx, c.y + dy) is { } beyond ? beyond != tile : !filled.Contains(layer)))) sides |= side;
            }
            return sides;

            uint? At(int x, int y) => x < 0 || y < 0 || x >= source.Width || y >= source.Height ? null : layer.Gids[y * source.Width + x];
        }
    }

    public bool HasTile(uint gid) => gid != 0 && Layers[0].Cells.Contains(gid);

    public IEnumerable<(int Column, int Row)> PlacesOf(uint gid) => Enumerable.Range(0, Layers[0].Cells.Length).Where(i => Layers[0].Cells[i] == gid).Select(i => (i % Width, i / Width));

    public Sides EdgesAt(int column, int row) =>
        (Columns.HasStartEdge(column) ? Sides.Left : 0) | (Columns.HasEndEdge(column) ? Sides.Right : 0) | (Rows.HasStartEdge(row) ? Sides.Top : 0) | (Rows.HasEndEdge(row) ? Sides.Bottom : 0);

    public (int Column, int Row)? CellFor(Sides edges, int column, int row) =>
        Columns.Line(edges.HasFlag(Sides.Left), edges.HasFlag(Sides.Right), column) is { } c && Rows.Line(edges.HasFlag(Sides.Top), edges.HasFlag(Sides.Bottom), row) is { } r ? (c, r) : null;

    public override string ToString() => $"{box}";
}

/// <summary>Paints, cuts and moves blocks of terrain on a map, and fixes the edges of terrain of the same kind beside them.</summary>
class BlockPainter
{
    /// <summary>The way out at each side.</summary>
    public static readonly (Sides Side, int X, int Y)[] Around = [(Sides.Left, -1, 0), (Sides.Right, 1, 0), (Sides.Top, 0, -1), (Sides.Bottom, 0, 1)];

    readonly TmxMap map;
    readonly BlockExample[] examples;
    /// <summary>The cells of each layer that the examples use, as they are so far. The first is the art's.</summary>
    readonly Dictionary<string, uint[]> cells;
    readonly string artLayer;
    readonly List<string> notes = [];

    /// <param name="isCut">Only to cut, which works on whichever layers have the terrain, so the examples can be on different ones.</param>
    public BlockPainter(TmxMap map, BlockExample[] examples, bool isCut = false)
    {
        (this.map, this.examples) = (map, examples);
        artLayer = examples[0].Layers[0].Layer;
        if (!isCut && examples.FirstOrDefault(e => e.Layers[0].Layer != artLayer) is { } other)
            throw new CliError($"the example blocks are on different layers, {Text.Quote(artLayer)} and {Text.Quote(other.Layers[0].Layer)}; pass --to-layer <name>, the layer to paint on");
        notes.AddRange(examples.SelectMany(e => e.Stray));
        cells = examples.SelectMany(e => e.Layers).Select(l => l.Layer).Distinct().ToDictionary(n => n, n => map.FindLayer(n).Gids.ToArray());
    }

    uint[] Art => cells[artLayer];

    public void Note(string note) => notes.Add(note);

    bool IsInMap(int x, int y) => x >= 0 && y >= 0 && x < map.Width && y < map.Height;
    static bool IsIn(CellBox box, int x, int y) => x >= box.Left && y >= box.Top && x < box.Right && y < box.Bottom;
    bool IsSameTerrain(uint gid) => examples.Any(e => e.HasTile(gid));
    public static IEnumerable<(int X, int Y)> CellsOf(CellBox box) => from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width) select (x, y);

    /// <param name="open">Sides to paint without an edge.</param>
    /// <param name="join">Whether it grows together with terrain of the same kind on its layer.</param>
    public void Paint(CellBox box, Sides open, bool join)
    {
        var before = Art.ToArray();
        var painted = CellsOf(box).Select(c => (c.X, c.Y, Found: Find(c.X, c.Y))).ToArray();
        var covered = CellsOf(box).Count(c => before[Index(c)] is not 0 and var g && !IsSameTerrain(g));
        if (covered > 0) notes.Add($"replaced {covered} cells of other tiles on {Text.Quote(artLayer)}");
        var kept = new Dictionary<string, List<int>>();
        foreach (var (x, y, (example, column, row)) in painted)
            foreach (var (layer, tiles) in example.Layers)
            {
                var i = y * map.Width + x;
                // Where the block has nothing, such as below one-way collision, what is there stays.
                if (tiles[row * example.Width + column] is not 0 and var tile) cells[layer][i] = tile;
                else if (join && cells[layer][i] != 0 && example.Layers.Any(l => l.Layer == layer && l.Cells.Contains(cells[layer][i])) && IsSameTerrain(before[i])) cells[layer][i] = 0;
                else if (cells[layer][i] != 0) (kept.TryGetValue(layer, out var list) ? list : kept[layer] = []).Add(i);
            }
        foreach (var (layer, list) in kept) notes.Add($"{Text.Quote(layer)} keeps {list.Count} cells where the block has nothing:\n{Rows(list)}");
        if (join) FixAround(box, before, isCut: false);
        foreach (var (side, dx, dy) in Around)
        {
            var line = CellsOf(box).Where(c => !IsIn(box, c.X + dx, c.Y + dy)).ToArray();
            if (!open.HasFlag(side) && line.All(c => IsInMap(c.X + dx, c.Y + dy) && Art[Index((c.X + dx, c.Y + dy))] is not 0 and var g && !IsSameTerrain(g))
                && line.Any(c => EdgeShows(c.X, c.Y, side)))
                notes.Add($"its {side.ToString().ToLowerInvariant()} side has an edge against other tiles; --open {side.ToString().ToLowerInvariant()} leaves the edge out");
            else if (join && !open.HasFlag(side) && !line.Any(c => IsInMap(c.X + dx, c.Y + dy)) && !line.Any(c => EdgeShows(c.X, c.Y, side, mayOpen: false)))
                notes.Add($"no edge at the {side.ToString().ToLowerInvariant()}, the border of the map; --no-join paints all edges");
            // Nothing beyond the block, seen from its collision: its art may stand in front of other art.
            else if (!open.HasFlag(side) && cells.Count > 1 && !line.Any(c => EdgeShows(c.X, c.Y, side, mayOpen: false))
                && line.All(c => IsInMap(c.X + dx, c.Y + dy) && cells.Values.All(l => l[Index((c.X + dx, c.Y + dy))] == 0)))
                notes.Add($"its {side.ToString().ToLowerInvariant()} side has no edge although nothing is beyond it, because the example has no such edge");
        }

        bool EdgeShows(int x, int y, Sides side, bool mayOpen = true) => painted.First(p => (p.X, p.Y) == (x, y)).Found is var (e, c, r) && e.EdgesAt(c, r) is var edges && edges.HasFlag(side) && (!mayOpen || e.CellFor(edges & ~side, c, r) != null);

        (BlockExample Example, int Column, int Row) Find(int x, int y)
        {
            Sides edges = 0, mapEdges = 0;
            foreach (var (side, dx, dy) in Around)
            {
                var (nextX, nextY) = (x + dx, y + dy);
                if (IsIn(box, nextX, nextY) || open.HasFlag(side)) continue;
                // Terrain goes on past the map, if the example shows what that looks like.
                if (!IsInMap(nextX, nextY) && join) mapEdges |= side;
                else if (!join || !IsSameTerrain(before[Index((nextX, nextY))])) edges |= side;
            }
            foreach (var tried in new[] { edges, edges | mapEdges & (Sides.Left | Sides.Right), edges | mapEdges & (Sides.Top | Sides.Bottom), edges | mapEdges })
                foreach (var example in examples)
                    if (example.CellFor(tried, x - box.Left - 1, y - box.Top - 1) is var (column, row)) return (example, column, row);
            throw new CliError($"the example has no tile for cell {x},{y}, which has {Describe(edges)}. Give one more --like <box>: a block that has such a cell" +
                (Both(edges, Sides.Left | Sides.Right) ? ", one cell wide" : Both(edges, Sides.Top | Sides.Bottom) ? ", one cell high" : ", at least three cells wide and high") + "; or paint a bigger or smaller box");
        }

        static bool Both(Sides edges, Sides pair) => (edges & pair) == pair;
    }

    static string Describe(Sides edges) => edges == 0 ? "no edges" : $"its edge at the {string.Join(" and ", Around.Where(a => edges.HasFlag(a.Side)).Select(a => a.Side.ToString().ToLowerInvariant()))}";

    /// <summary>Empties a box on every layer that has terrain or collision in it, and gives the terrain around it edges.</summary>
    /// <param name="only">The one layer whose art goes, or null. Where other layers still show terrain, its collision stays.</param>
    public void Cut(CellBox box, string? only)
    {
        var collision = new Collision(map, CollisionRule.For(map.File, null).Engine, []);
        var terrain = new Terrain(map, collision);
        var layers = map.Layers.Where(l => terrain.ArtLayers.Contains(l) || examples.Any(e => e.Layers[0].Layer == l.Name)).ToArray();
        var cut = layers.Where(l => only != null ? l.Name == only : CellsOf(box).Any(c => HasTerrain(l, Index(c)))).ToArray();
        if (only != null && cut.Length == 0) cut = [map.FindLayer(only)];
        // Terrain that ends at a box that is empty already gets its edges too.
        var beside = only != null ? cut : layers.Where(l => cut.Contains(l) || CellsBeside(map, box).Any(c => HasTerrain(l, Index(c)))).ToArray();
        if (beside.Length == 0)
            throw new CliError($"no layer has terrain in or beside {box}. Pass --to-layer <name>, the layer to cut. Layers with tiles in the box: " +
                string.Join(", ", layers.Where(l => CellsOf(box).Any(c => l.Gids[Index(c)] != 0)).Select(l => Text.Quote(l.Name)).DefaultIfEmpty("none")));

        var kept = CellsOf(box).Select(Index).Where(i => layers.Any(l => !cut.Contains(l) && HasTerrain(l, i))).ToList();
        var solid = map.Layers.Except(layers).Where(l => examples.Any(e => e.Layers.Skip(1).Any(o => o.Layer == l.Name)) || CellsOf(box).Any(c => l.Gids[Index(c)] is not 0 and var g && collision.Of(g).Length > 0));
        foreach (var layer in beside.Concat(solid)) cells.TryAdd(layer.Name, [.. layer.Gids]);
        foreach (var layer in cut) foreach (var c in CellsOf(box)) cells[layer.Name][Index(c)] = 0;
        foreach (var layer in solid) foreach (var i in CellsOf(box).Select(Index).Except(kept)) cells[layer.Name][i] = 0;
        foreach (var layer in beside) FixAround(box, layer.Gids, isCut: true, layer.Name);
        if (kept.Count > 0) notes.Add($"collision stays where other layers still have terrain; without --to-layer it is cut too:\n{Rows(kept)}");

        bool HasTerrain(Layer layer, int i) => layer.Gids[i] is not 0 and var g && (terrain.IsTerrain(layer, g) || (IsSameTerrain(g) && !terrain.IsScenery(layer, g)));
    }

    public static IEnumerable<(int X, int Y)> CellsBeside(TmxMap map, CellBox box) => Around.SelectMany(a => CellsOf(box).Select(c => (X: c.X + a.X, Y: c.Y + a.Y)))
        .Where(c => !IsIn(box, c.X, c.Y) && c.X >= 0 && c.Y >= 0 && c.X < map.Width && c.Y < map.Height);

    /// <summary>Changes the tiles beside a box to those with one edge more or fewer, where terrain of the same kind has come or gone.</summary>
    /// <param name="layer">The layer the art is on, if it isn't the examples'.</param>
    void FixAround(CellBox box, uint[] before, bool isCut, string? layer = null)
    {
        var art = cells[layer ?? artLayer];
        var unknown = new List<int>();
        var wasEmpty = CellsOf(box).All(c => before[Index(c)] == 0);
        foreach (var (side, dx, dy) in Around)
            foreach (var (insideX, insideY) in CellsOf(box).Where(c => !IsIn(box, c.X + dx, c.Y + dy) && IsInMap(c.X + dx, c.Y + dy)))
            {
                var (inside, i) = (Index((insideX, insideY)), Index((insideX + dx, insideY + dy)));
                // The side of the outer cell that faces the box.
                var facing = side switch { Sides.Left => Sides.Right, Sides.Right => Sides.Left, Sides.Top => Sides.Bottom, _ => Sides.Top };
                var tile = art[i];
                if (tile == 0 || (isCut ? art[inside] != 0 : IsSameTerrain(before[inside]))) continue;
                if (!IsSameTerrain(tile)) { if (isCut && (before[inside] != 0 || wasEmpty)) unknown.Add(i); continue; }
                if (!Fix(art, i, tile, facing, isCut)) unknown.Add(i);
            }
        if (unknown.Count == 0) return;
        unknown.Sort();
        notes.Add($"{Text.Quote(layer ?? artLayer)}: left as they are, since no example has their tile {(isCut ? "with" : "without")} that edge (add a --like block that has it, or set them):\n" +
            string.Join("\n", unknown.GroupBy(i => map.TileName(art[i])).Select(g => $"  {g.Key}\n{Rows([.. g])}")));
    }

    bool Fix(uint[] art, int i, uint tile, Sides facing, bool edge)
    {
        var (x, y) = (i % map.Width, i / map.Width);
        Sides actual = 0;
        foreach (var (side, dx, dy) in Around)
            if (side != facing && IsInMap(x + dx, y + dy) && art[(y + dy) * map.Width + x + dx] == 0) actual |= side;
        if (!edge) actual |= facing;
        foreach (var example in examples)
            // The same tile can be in several places. The one with the edges it has here says the most.
            foreach (var (column, row) in example.PlacesOf(tile).OrderBy(p => int.PopCount((int)(example.EdgesAt(p.Column, p.Row) ^ actual))))
            {
                var has = example.EdgesAt(column, row);
                if (has.HasFlag(facing) == edge) return true;
                var isColumn = facing is Sides.Left or Sides.Right;
                var wanted = edge ? has | facing : has & ~facing;
                var line = isColumn ? example.Columns.Line(wanted.HasFlag(Sides.Left), wanted.HasFlag(Sides.Right), Math.Max(0, column - 1))
                    : example.Rows.Line(wanted.HasFlag(Sides.Top), wanted.HasFlag(Sides.Bottom), Math.Max(0, row - 1));
                if (line is not { } to) continue;
                foreach (var (layer, tiles) in example.Layers)
                    if ((layer == example.Layers[0].Layer ? art : cells[layer]) is var target && target[i] == tiles[row * example.Width + column]) target[i] = isColumn ? tiles[row * example.Width + to] : tiles[to * example.Width + column];
                return true;
            }
        return false;
    }

    /// <summary>Takes the block that the first example is away, and puts back what belongs under it as far as that is known.</summary>
    /// <param name="under">The map as it was without the block, or null.</param>
    /// <param name="next">Where the block goes, which needs nothing put back.</param>
    public void TakeAway(CellBox box, TmxMap? under, CellBox next)
    {
        var before = Art.ToArray();
        var block = examples[0].Layers;
        foreach (var (layer, tiles) in block)
        {
            var old = under?.FindLayer(layer).Gids;
            var at = 0;
            foreach (var c in CellsOf(box))
                if (tiles[at++] != 0) cells[layer][Index(c)] = old == null ? 0 : map.Convert(under!, old[Index(c)]);
        }
        FixAround(box, before, isCut: true);
        if (under != null) return;

        notes.Add($"{Text.Quote(artLayer)}: the cells it left are empty. A map doesn't record what a block replaced on its own layer; --under <older map> puts that back");
        // The art still there tells what collision belongs with it: the same as beside the block where all the art is the same.
        var shared = block.Skip(1).Select(l => l.Layer).ToArray();
        var art = map.Layers.Where(l => l.Name != artLayer && !shared.Contains(l.Name) && l.MovesWithMap).Select(l => CellsOfLayer(l.Name)).Append(Art).ToArray();
        var terrain = new Terrain(map, new Collision(map, CollisionRule.For(map.File, null).Engine, []));
        foreach (var (layer, tiles) in block.Skip(1))
        {
            var (restored, unknown, at) = (new List<int>(), new List<int>(), 0);
            foreach (var c in CellsOf(box))
            {
                if (tiles[at++] == 0) continue;
                var i = Index(c);
                var beside = new[] { -1, 1 }.Select(step => Beside(c.X, c.Y, step)).OfType<int>().Select(j => cells[layer][j]).Distinct().ToArray();
                // Terrain that is still seen there keeps the collision it has everywhere else.
                if (beside.Length != 1 && terrain.ArtLayers.Select(l => (Layer: l, Tile: CellsOfLayer(l.Name)[i])).LastOrDefault(t => t.Tile != 0) is ({ } top, var seen)
                    && terrain.IsTerrain(top, seen) && terrain.UsualOn(map.FindLayer(layer), top, seen) is not 0 and var usual) beside = [usual];
                if (beside is [var tile]) cells[layer][i] = tile;
                if (IsIn(next, c.X, c.Y)) continue;
                if (beside.Length != 1) unknown.Add(i);
                else if (beside[0] != 0) restored.Add(i);
            }
            if (restored.Count > 0)
                notes.Add($"{Text.Quote(layer)}: put back under it what the same art has elsewhere: {string.Join(", ", restored.Select(i => map.TileName(cells[layer][i])).Distinct())}\n{Rows(restored)}");
            if (unknown.Count > 0) notes.Add($"{Text.Quote(layer)}: can't tell what belongs under it here, so these are empty; check them:\n{Rows(unknown)}");
        }

        int? Beside(int x, int y, int step)
        {
            for (var other = x + step; other >= 0 && other < map.Width; other += step)
                if (!IsIn(box, other, y) && art.All(l => l[y * map.Width + other] == l[y * map.Width + x])) return y * map.Width + other;
            return null;
        }
    }

    int Index((int X, int Y) c) => c.Y * map.Width + c.X;

    /// <summary>The working cells of a layer, for changes beside the blocks'.</summary>
    public uint[] CellsOfLayer(string layer) => cells.TryGetValue(layer, out var gids) ? gids : cells[layer] = [.. map.FindLayer(layer).Gids];

    string Rows(List<int> list) => Rows(map, list);

    public static string Rows(TmxMap map, List<int> list) => string.Join("\n", CellList.Lines(map.Width, [.. list.Distinct().Order()]).Select(l => "  " + l));

    /// <summary>Puts the changes in the editor and returns what to print.</summary>
    public string Save(MapEditor editor)
    {
        var changes = editor.SetCells(cells);
        var from = examples.Select(e => $"block {e}: art from {Text.Quote(e.ArtLayer)}" +
            (e.Layers.Length > 1 ? $", collision from {string.Join(", ", e.Layers.Skip(1).Select(l => Text.Quote(l.Layer)))}" : ", no collision layer") +
            (e.Unused.Length > 0 ? $"; not part of it: {string.Join(", ", e.Unused.Select(Text.Quote))}" : ""));
        return string.Join("\n", [changes, .. from, .. notes]);
    }
}
