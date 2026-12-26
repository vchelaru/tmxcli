namespace TmxCli;

/// <summary>Paints and erases a terrain set of any type and number of colors as Tiled's terrain brush does.</summary>
/// <remarks>
/// A color sits at a place: a corner or a side of a cell, numbered as in a wangid. The drawing fixes colors at places. A cell gets the tile that has
/// all of those, and at its other places the colors closest to what the cell had. Then the cells beside it that no longer match get other tiles.
/// </remarks>
class TerrainBrush
{
    /// <summary>What a cell should have at each place, where <see cref="Any"/> is no wish, and which of those it has to have.</summary>
    class Wish(int[] colors)
    {
        public int[] Colors { get; } = colors;
        public bool[] IsFixed { get; } = new bool[8];

        public void Fix(int place, int color) => (Colors[place], IsFixed[place]) = (color, true);
        public bool Allows(int[] wangId) => Enumerable.Range(0, 8).All(p => !IsFixed[p] || Colors[p] == wangId[p]);
    }

    const int Any = -1, MostStrokes = 20;
    static readonly int[] Corners = [1, 3, 5, 7], Edges = [0, 2, 4, 6], Everywhere = [0, 1, 2, 3, 4, 5, 6, 7];

    readonly TmxMap map;
    readonly Tileset tileset;
    readonly WangSet set;
    readonly int color;
    readonly TerrainDrawing drawing;
    readonly uint[] old, art;
    /// <summary>The tiles to pick from, mirrored and turned ones included, and the empty cell.</summary>
    readonly List<(TileChoice Tile, int[] WangId)> choices;
    /// <summary>How many tiles it takes to get from one color to another, or null. 0 is no color.</summary>
    readonly int?[,] steps;
    readonly int longest;
    readonly Dictionary<int, Wish> wishes = [];
    readonly HashSet<int> done = [], unfit = [];
    readonly SortedSet<uint> disabled = [];

    /// <param name="old">The layer's cells before.</param>
    TerrainBrush(TmxMap map, Tileset tileset, WangSet set, int color, uint[] old, TerrainDrawing drawing)
    {
        (this.map, this.tileset, this.set, this.color, this.old, this.drawing) = (map, tileset, set, color, old, drawing);
        art = [.. old];
        if (set.Tiles.FirstOrDefault(t => t.Value.Any(c => c > set.Colors.Length)) is { Value: not null } wrong)
            throw new CliError($"tile {wrong.Key} has a color that terrain {Text.Quote(set.Name)} lacks, which Tiled refuses to load: {string.Join(",", wrong.Value)}");
        choices = Choices();
        (steps, longest) = Steps();
    }

    /// <param name="color">The number of the color, from 1.</param>
    public static string Paint(TmxMap map, Tileset tileset, WangSet set, int color, string layer, TerrainDrawing drawing, MapEditor editor)
    {
        var before = map.FindLayer(layer).Gids;
        // A cell that no tile fitted can have one once the cells around it have changed. So the stroke is repeated, and a second run changes nothing.
        // Should it never settle, the first stroke counts, which is what Tiled's brush does.
        var strokes = new List<TerrainBrush> { Stroke(before) };
        while (!strokes[^1].IsSettled && strokes.Count < MostStrokes) strokes.Add(Stroke(strokes[^1].art));
        var brush = strokes[^1].IsSettled ? strokes[^1] : strokes[0];
        var name = $"terrain {Text.Quote(set.Name)}{(set.Colors.Length > 1 ? $", color {set.ColorName(color)}," : "")} on {Text.Quote(layer)}";
        return string.Join("\n", [editor.SetCells([new(layer, brush.art)]), name, .. brush.Notes(layer, before)]);

        TerrainBrush Stroke(uint[] old)
        {
            var stroke = new TerrainBrush(map, tileset, set, color, old, drawing);
            stroke.Paint();
            return stroke;
        }
    }

    /// <summary>Whether the same stroke again changes nothing.</summary>
    bool IsSettled => unfit.Count == 0 || art.SequenceEqual(old);

    void Paint()
    {
        // Terrain goes over what is erased beside it, so it is fixed last.
        var ground = drawing.Cells.Where(c => c.Value == '#').Select(c => c.Key).ToHashSet();
        foreach (var cell in drawing.Cells.Keys.Except(ground)) FixCell(cell, 0, Everywhere);
        var places = set.PlacesOf(color);
        if (places == TerrainPlaces.Edges) FixPath(ground);
        else foreach (var cell in ground) FixCell(cell, color, places == TerrainPlaces.Corners ? Corners : Everywhere);

        var region = wishes.Keys.ToHashSet();
        var bounds = CellList.Bounds(map.Width, [.. region]);
        var next = new List<int>();
        foreach (var cell in InBrushOrder(region)) Place(cell);
        while (next.Count > 0)
        {
            var now = next;
            next = [];
            foreach (var cell in now) Place(cell);
        }

        var missing = drawing.Cells.Keys.Where(unfit.Contains).Order().GroupBy(c => Needs(wishes[c])).ToArray();
        if (missing.Length > 0)
            throw new CliError($"terrain {Text.Quote(set.Name)} has no tile for these cells:\n{string.Join("\n", missing.Select(m => $"  {m.Key}\n{CellList.Rows(map, m)}"))}{Disabled()}\nDraw the shape so that they aren't needed, or give tiles those colors in Tiled");

        void Place(int cell)
        {
            if (done.Contains(cell)) return;
            if (Best(wishes[cell], cell) is not { } gid)
            {
                unfit.Add(cell);
                return;
            }
            unfit.Remove(cell);
            done.Add(cell);
            art[cell] = gid;
            var placed = WangIdOf(gid);
            foreach (var d in Everywhere)
            {
                if (Next(cell, d) is not { } other || done.Contains(other)) continue;
                if (!wishes.TryGetValue(other, out var wish)) wishes[other] = wish = new([.. Enumerable.Repeat(Any, 8)]);
                foreach (var (theirs, mine) in Shared(d)) wish.Fix(theirs, placed[mine]);
                if (d % 2 != 0 || region.Contains(other) || !IsNear(other)) continue;
                var has = WangIdOf(old[other]);
                if (wish.Allows(has)) continue;
                foreach (var p in Everywhere) if (!wish.IsFixed[p]) wish.Colors[p] = has[p];
                next.Add(other);
            }
        }

        // A change reaches as far from the drawing as the longest way from one color to another.
        bool IsNear(int cell) => cell % map.Width >= bounds.Left - longest && cell % map.Width < bounds.Right + longest && cell / map.Width >= bounds.Top - longest && cell / map.Width < bounds.Bottom + longest;
    }

    /// <summary>Fixes a color in a whole cell, and where the cells around it touch it.</summary>
    void FixCell(int cell, int color, int[] places)
    {
        foreach (var p in places.Where(set.Uses)) WishOf(cell).Fix(p, color);
        foreach (var d in Everywhere)
            if (Next(cell, d) is { } other)
                foreach (var (theirs, mine) in Shared(d))
                    if (places.Contains(mine) && set.Uses(mine)) WishOf(other).Fix(theirs, color);
    }

    /// <summary>Fixes the color on the sides between the cells, as dragging the brush from one to the next does.</summary>
    void FixPath(HashSet<int> cells)
    {
        var alone = cells.Where(c => !Edges.Any(d => Next(c, d) is { } other && cells.Contains(other))).ToArray();
        if (alone.Length > 0)
            throw new CliError($"color {set.ColorName(color)} of terrain {Text.Quote(set.Name)} is on the sides of tiles, so it goes from a cell to the next one, and these have none beside them:\n{CellList.Rows(map, alone)}\nDraw at least two # side by side or one above the other; to join a road that is there, start on its last cell");
        foreach (var cell in cells)
            foreach (var d in Edges)
                if (Next(cell, d) is { } other && cells.Contains(other)) WishOf(cell).Fix(d, color);
    }

    Wish WishOf(int cell) => wishes.TryGetValue(cell, out var wish) ? wish : wishes[cell] = new([.. WangIdOf(old[cell])]);

    /// <summary>The places where a cell touches the one in a direction, as that one's place and its own. Beside a side are two corners as well.</summary>
    static (int Theirs, int Mine)[] Shared(int direction) => direction % 2 != 0
        ? [((direction + 4) % 8, direction)]
        : [((direction + 4) % 8, direction), ((direction + 3) % 8, (direction + 1) % 8), ((direction + 5) % 8, (direction + 7) % 8)];

    int? Next(int cell, int direction)
    {
        var (dx, dy) = TerrainRole.Direction(direction);
        var (x, y) = (cell % map.Width + dx, cell / map.Width + dy);
        return x < 0 || y < 0 || x >= map.Width || y >= map.Height ? null : y * map.Width + x;
    }

    /// <summary>The tile for a cell, or null when none fits. What is there stays if it is as good as any.</summary>
    uint? Best(Wish wish, int cell)
    {
        var fits = choices.Select(c => (c.Tile, Distance: Distance(wish, c.WangId))).Where(c => c.Distance != null).ToArray();
        // A tile with the probability 0 counts here, as in Tiled: it keeps one that is farther off from being taken.
        var least = fits.Min(c => c.Distance);
        if (Distance(wish, WangIdOf(old[cell])) is { } has && !(has > least)) return old[cell];
        var best = fits.Where(c => c.Distance == least).Select(c => c.Tile).ToArray();
        var enabled = best.Where(t => t.Weight > 0).ToArray();
        if (enabled.Length > 0) return TerrainPainter.Pick(enabled, cell, map.Width);
        disabled.UnionWith(best.Select(t => map.TileOf(t.Gid).Id));
        return null;
    }

    /// <summary>How far a tile's colors are from the wanted ones in all, or null when it can't be there.</summary>
    int? Distance(Wish wish, int[] wangId)
    {
        if (!wish.Allows(wangId)) return null;
        int? sum = 0;
        for (var p = 0; p < 8; p++) if (wish.Colors[p] != Any) sum += steps[wish.Colors[p], wangId[p]];
        return sum;
    }

    /// <summary>A cell's colors. Another tileset's tile has none.</summary>
    int[] WangIdOf(uint gid)
    {
        if (gid == 0) return new int[8];
        var (owner, id) = map.TileOf(gid);
        return owner == tileset && set.Tiles.TryGetValue(id, out var wangId) ? set.Masked(WangSet.Flip(wangId, Gid.FlipsOf(gid))) : new int[8];
    }

    List<(TileChoice, int[])> Choices()
    {
        var weights = tileset.Details.Element.All("tile").Where(t => t["probability"] != null).ToDictionary(t => uint.Parse(t["id"]!), t => Num.Parse(t["probability"]!));
        var tiles = set.Tiles.Where(t => t.Value.Any(c => c != 0)).ToArray();
        var list = new List<(TileChoice, int[])>();
        var known = new HashSet<string>();
        foreach (var (id, _) in tiles) Add(id, 0);
        foreach (var (id, _) in tiles)
            foreach (var flips in set.Transformations.Skip(1))
                if (!set.PrefersUntransformed || !known.Contains(Key(id, flips))) Add(id, flips);
        list.Add((new(0, 1), new int[8]));
        return list;

        int[] Turned(uint id, uint flips) => set.Masked(WangSet.Flip(set.Tiles[id], flips));
        string Key(uint id, uint flips) => string.Join(",", Turned(id, flips));

        void Add(uint id, uint flips)
        {
            var wangId = Turned(id, flips);
            known.Add(Key(id, flips));
            // A tile is as likely as its own probability times that of the color at each place.
            var weight = wangId.Where(c => c != 0).Aggregate(weights.GetValueOrDefault(id, 1), (all, c) => all * set.ColorWeights[c - 1]);
            list.Add((new(map.GidOf(tileset, id) | flips, weight), wangId));
        }
    }

    /// <summary>Two colors are a step apart when a tile has both at its corners or both at its sides. No color is only ever one step away.</summary>
    (int?[,] Steps, int Longest) Steps()
    {
        var count = set.Colors.Length + 1;
        var beside = new HashSet<int>[count];
        for (var c = 0; c < count; c++) beside[c] = [];
        foreach (var wangId in set.Tiles.Values.Select(set.Masked))
            foreach (var kind in new[] { Corners, Edges })
                foreach (var one in kind)
                    foreach (var other in kind) beside[wangId[one]].Add(wangId[other]);

        var (result, most) = (new int?[count, count], 1);
        for (var a = 1; a < count; a++)
        {
            foreach (var b in beside[a]) result[a, b] = 1;
            if (result[a, 0] != null) result[0, a] = 1;
            result[a, a] = 0;
        }
        result[0, 0] = 0;
        // Ways through a third color, or through no color, until none gets shorter. The longest counts even if a shorter one turns up later, as in Tiled.
        for (var isShorter = true; isShorter;)
        {
            isShorter = false;
            foreach (var (a, b, c) in from a in Enumerable.Range(1, count - 1) from b in Enumerable.Range(1, count - 1) where a != b from c in Enumerable.Range(0, count) select (a, b, c))
            {
                if (result[a, c] + result[b, c] is not { } way || way >= result[a, b]) continue;
                result[a, b] = result[b, a] = way;
                most = Math.Max(most, way);
                isShorter = true;
            }
        }
        return (result, most);
    }

    /// <summary>The order in which Tiled's brush goes through the cells: rows with the same runs of cells form a block, and it does one run's part of a block after the other.</summary>
    IEnumerable<int> InBrushOrder(HashSet<int> cells)
    {
        var block = new List<int>();
        (int First, int Last)[] runs = [];
        foreach (var row in cells.GroupBy(c => c / map.Width).OrderBy(r => r.Key))
        {
            var own = new List<(int First, int Last)>();
            foreach (var x in row.Select(c => c % map.Width).Order())
                if (own.Count > 0 && own[^1].Last == x - 1) own[^1] = (own[^1].First, x);
                else own.Add((x, x));
            if (block.Count > 0 && (block[^1] != row.Key - 1 || !own.SequenceEqual(runs)))
            {
                foreach (var cell in Block()) yield return cell;
                block.Clear();
            }
            runs = [.. own];
            block.Add(row.Key);
        }
        foreach (var cell in Block()) yield return cell;

        int[] Block() => [.. from run in runs from y in block from x in Enumerable.Range(run.First, run.Last - run.First + 1) select y * map.Width + x];
    }

    /// <summary>"Sand at the top left, no color at the top".</summary>
    string Needs(Wish wish)
    {
        string[] names = ["top", "top right", "right", "bottom right", "bottom", "bottom left", "left", "top left"];
        var needs = Everywhere.Where(p => wish.IsFixed[p] && set.Uses(p)).GroupBy(p => wish.Colors[p]).OrderByDescending(g => g.Key).ToArray();
        return string.Join("; ", needs.Select(g => $"{(g.Key == 0 ? "no color" : $"color {set.ColorName(g.Key)}")} at {string.Join(", ", g.Select(p => names[p]))}"));
    }

    string Disabled() => disabled.Count == 0 ? "" : $"\ntiles that would fit but are never picked, since their probability or their color's is 0: {string.Join(",", disabled)}";

    IEnumerable<string> Notes(string layer, uint[] before)
    {
        var ground = art.Index().Where(c => c.Item != before[c.Index] && WangIdOf(c.Item).Any(p => p != 0) && WangIdOf(before[c.Index]).All(p => p == 0)).Select(c => c.Index).ToArray();
        var covered = ground.Where(c => before[c] != 0).ToArray();
        if (covered.Length > 0) yield return CellList.Replaced(map, [.. covered.Select(c => before[c])]);
        if (TerrainPainter.InFront(map, layer, ground) is { } front) yield return front;
        if (unfit.Count > 0) yield return $"no tile of the set fits these cells beside the shape, so they stay as they were, as with Tiled's brush:\n{CellList.Rows(map, unfit)}{Disabled()}";
        if (!IsSettled) yield return "the same command again changes more cells beside those";
    }
}
