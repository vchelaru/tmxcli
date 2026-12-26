namespace TmxCli;

/// <summary>
/// Paints and erases one color of a terrain set that has colors instead of roles. The drawing asks for colors at places of cells, which the
/// cells around share. Each cell changes at most once, and from then on its neighbors have to agree with it.
/// </summary>
class TerrainBrush
{
    readonly TmxMap map;
    readonly BrushTiles tiles;
    readonly WangSet set;
    readonly int color;
    readonly Dictionary<int, char> drawn;
    readonly uint[] old, art;
    /// <summary>What the drawing asks of each cell, and that with the colors of the changed cells beside it.</summary>
    readonly Marks[] asked, need;
    readonly bool[] changed;
    /// <summary>The drawn cells that have what was asked, changed or not.</summary>
    readonly HashSet<int> settled = [];
    /// <summary>The cells that no tile fits, with what they need.</summary>
    readonly Dictionary<int, Marks> stuck = [];
    /// <summary>The cells to look at. Drawn ones come first, then those beside them and so on, and of those the ones that need the most.</summary>
    readonly PriorityQueue<(int Cell, int Ring), (int Ring, int Free, int Cell)> open = new();
    CellBox reach;

    /// <summary>How the messages call it.</summary>
    string Name => $"terrain {Text.Quote(set.Name)}";

    TerrainBrush(TmxMap map, BrushTiles tiles, WangSet set, int color, Dictionary<int, char> drawn, uint[] old)
    {
        (this.map, this.tiles, this.set, this.color, this.drawn, this.old) = (map, tiles, set, color, drawn, old);
        art = [.. old];
        changed = new bool[old.Length];
        asked = new Marks[old.Length];
        Array.Fill(asked, Marks.AllAny);
        Ask();
        need = [.. asked];
    }

    /// <param name="color">Counted from 1.</param>
    public static string Paint(TmxMap map, Tileset tileset, WangSet set, int color, string layer, TerrainDrawing drawing, MapEditor editor)
    {
        foreach (var what in drawing.Cells.Values)
            if (what is '/' or '\\') throw new CliError($"terrain {Text.Quote(set.Name)} has no slopes, so --draw takes no {what} for it");
        var brush = new TerrainBrush(map, new(map, tileset, set), set, color, drawing.Cells, map.FindLayer(layer).Gids);
        brush.Run();
        var notes = brush.Notes(layer);
        return string.Join("\n", [editor.SetCells([new(layer, brush.art)]), $"{brush.Name}{(set.Colors.Length > 1 ? $", color {set.ColorNames[color - 1]}," : "")} on {Text.Quote(layer)}", .. notes]);
    }

    void Ask()
    {
        var (corners, sides) = tiles.WhereIs(color);
        // A mixed set that has the color only at corners or only on sides is painted as a set of that type.
        var isRoad = set.Type == "edge" || (sides && !corners);
        int[] places = [.. tiles.Places.Where(p => corners == sides || p % 2 == (corners ? 1 : 0))];
        var cells = new HashSet<int>();
        foreach (var (cell, what) in drawn)
            if (what == '-')
                foreach (var place in tiles.Places) AskAt(cell, place, 0);
        // After the erased cells, since a # wins where the two touch.
        var alone = new List<int>();
        foreach (var (cell, what) in drawn)
        {
            if (what != '#') continue;
            int[] at = isRoad ? [.. places.Where(p => p % 2 == 0 && Next(cell, p) is { } next && drawn.GetValueOrDefault(next) == '#')] : places;
            if (at.Length == 0) alone.Add(cell);
            foreach (var place in at) AskAt(cell, place, color);
        }
        if (alone.Count > 0)
            throw new CliError($"{Name} has {(set.Colors.Length > 1 ? $"the color {set.ColorNames[color - 1]}" : "its color")} on the sides of its tiles, so it goes from each # to the # beside, above or below it. These cells have none beside them:\n{Rows(alone)}\nDraw at least two # in a row");

        var box = CellList.Bounds(map.Width, [.. cells]);
        reach = new(Math.Max(0, box.Left - tiles.Reach), Math.Max(0, box.Top - tiles.Reach), Math.Min(map.Width, box.Right + tiles.Reach), Math.Min(map.Height, box.Bottom + tiles.Reach));
        foreach (var cell in cells) Look(cell, drawn.ContainsKey(cell) ? 0 : 1, asked[cell]);

        void AskAt(int cell, int place, int what)
        {
            foreach (var (sharer, its) in Sharing(cell, place))
            {
                asked[sharer] = asked[sharer].With(its, what);
                cells.Add(sharer);
            }
        }
    }

    void Look(int cell, int ring, Marks needed) => open.Enqueue((cell, ring), (ring, tiles.Places.Count(p => needed[p] == Marks.Any), cell));

    void Run()
    {
        while (open.TryDequeue(out var next, out _))
        {
            var (cell, ring) = next;
            if (changed[cell]) continue;
            var had = tiles.MarksOf(old[cell]);
            var needed = need[cell];
            if (!tiles.Matches(had, needed))
            {
                needed = WithSettled(cell);
                var choices = FitOf(cell, needed, had).Choices;
                if (choices.Length == 0)
                {
                    stuck[cell] = needed;
                    continue;
                }
                stuck.Remove(cell);
                changed[cell] = true;
                art[cell] = TileChoice.Pick(choices, cell % map.Width, cell / map.Width);
                Tell(cell, tiles.MarksOf(art[cell]), ring + 1);
            }
            if (drawn.ContainsKey(cell)) settled.Add(cell);
        }
    }

    /// <summary>Has the cells around a changed one agree with it.</summary>
    void Tell(int cell, Marks marks, int ring)
    {
        foreach (var place in tiles.Places)
            foreach (var (beside, its) in Sharing(cell, place))
            {
                if (beside == cell || need[beside][its] == marks[place]) continue;
                need[beside] = need[beside].With(its, marks[place]);
                if (IsInReach(beside)) Look(beside, drawn.ContainsKey(beside) && !settled.Contains(beside) ? 0 : ring, need[beside]);
            }
    }

    /// <summary>What a cell needs, and the colors of the drawn cells beside it that stayed as they were. Otherwise it could take from those what they need.</summary>
    Marks WithSettled(int cell)
    {
        var needed = need[cell];
        foreach (var place in tiles.Places)
            foreach (var (beside, its) in Sharing(cell, place))
                if (needed[place] == Marks.Any && beside != cell && settled.Contains(beside)) needed = needed.With(place, tiles.MarksOf(art[beside])[its]);
        return needed;
    }

    /// <summary>The tiles for a cell. A drawn cell takes none that leaves another drawn cell without a tile, if it can.</summary>
    BrushFit FitOf(int cell, Marks needed, Marks had)
    {
        if (!drawn.ContainsKey(cell)) return tiles.Fit(needed, had);
        // Only a place that nothing is asked of can do that.
        var shared = tiles.Places.Where(p => needed[p] == Marks.Any).SelectMany(p => Sharing(cell, p).Where(s => s.Cell != cell && drawn.ContainsKey(s.Cell) && !settled.Contains(s.Cell)).Select(s => (Place: p, s.Cell, Its: s.Place))).ToLookup(s => s.Cell);
        if (shared.Count == 0) return tiles.Fit(needed, had);
        var fit = tiles.Fit(needed, had, marks => shared.All(other =>
        {
            var (its, itHad) = (other.Aggregate(WithSettled(other.Key), (n, s) => n.With(s.Its, marks[s.Place])), tiles.MarksOf(old[other.Key]));
            return tiles.Matches(itHad, its) || tiles.Fit(its, itHad).Choices.Length > 0;
        }));
        return fit.Choices.Length > 0 ? fit : tiles.Fit(needed, had);
    }

    bool IsInReach(int cell) => (cell % map.Width, cell / map.Width) is var (x, y) && x >= reach.Left && x < reach.Right && y >= reach.Top && y < reach.Bottom;

    List<string> Notes(string layer)
    {
        var never = stuck.SelectMany(s => tiles.Fit(s.Value, tiles.MarksOf(old[s.Key])).Never).Distinct().Order().ToArray();
        var neverPicked = never.Length == 0 ? "" : $"tiles that would fit but are never picked, since their probability or their color's is 0: {string.Join(",", never)}";
        var missing = stuck.Where(s => drawn.ContainsKey(s.Key) && !tiles.Matches(tiles.MarksOf(old[s.Key]), asked[s.Key])).ToArray();
        if (missing.Length > 0)
            throw new CliError($"{Name} has no tile for these cells:\n{string.Join("\n", missing.GroupBy(m => m.Value, m => m.Key).Select(g => $"  {g.Key}\n{Rows(g)}"))}\n" +
                (neverPicked == "" ? "" : $"{neverPicked}\n") +
                "The eight numbers are the colors that a tile needs there, from its top side clockwise as \"tmxcli tileset\" lists them, and * is any color near enough to what the cell had. Mark such a tile in Tiled, or draw another shape");

        var cells = Enumerable.Range(0, art.Length).Where(i => art[i] != old[i]).ToArray();
        var notes = CellList.OverOthers(map, layer, [.. cells.Where(i => !tiles.Has(old[i]))]).ToList();
        var around = cells.Where(i => !drawn.ContainsKey(i) && tiles.Has(old[i])).ToArray();
        if (around.Length > 0) notes.Add($"terrain outside the shape changed here:\n{Rows(around)}");
        if (stuck.Keys.Where(i => !drawn.ContainsKey(i)).ToArray() is { Length: > 0 } beside) notes.Add($"no tile of the set fits these cells beside the shape, so they stay as they were, as with Tiled's brush:\n{Rows(beside)}");
        if (stuck.Keys.Where(drawn.ContainsKey).ToArray() is { Length: > 0 } inside) notes.Add($"these cells already had what was drawn and stay as they were, but no tile of the set fits what changed beside them:\n{Rows(inside)}");
        if (neverPicked != "") notes.Add(neverPicked);
        // Beyond the reach, only the changed cells need anything.
        var apart = Enumerable.Range(0, art.Length).Where(i => !IsInReach(i) && !tiles.Matches(tiles.MarksOf(old[i]), need[i])).ToArray();
        if (apart.Length > 0) notes.Add($"these cells don't match what changed beside them, but are too far from the shape to change with it:\n{Rows(apart)}");
        return notes;
    }

    /// <summary>The cell in a direction of the wangid, or null past the map.</summary>
    int? Next(int cell, int place)
    {
        var (dx, dy) = TerrainRole.Direction(place);
        var (x, y) = (cell % map.Width + dx, cell / map.Width + dy);
        return x < 0 || y < 0 || x >= map.Width || y >= map.Height ? null : y * map.Width + x;
    }

    /// <summary>The cells that meet at a side or corner of a cell, itself included, each with the place it has there.</summary>
    IEnumerable<(int Cell, int Place)> Sharing(int cell, int place)
    {
        yield return (cell, place);
        if (Next(cell, place) is { } across) yield return (across, (place + 4) % 8);
        if (place % 2 == 0) yield break;
        // Of the two cells beside a corner, each has it at the other end of the side between.
        if (Next(cell, place - 1) is { } before) yield return (before, (place + 2) % 8);
        if (Next(cell, (place + 1) % 8) is { } after) yield return (after, (place + 6) % 8);
    }

    string Rows(IEnumerable<int> cells) => CellList.Rows(map, cells);
}
