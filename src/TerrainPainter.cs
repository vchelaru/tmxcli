namespace TmxCli;

/// <summary>Paints and erases terrain of any shape, with the tile that each cell needs, and fixes the terrain around it.</summary>
class TerrainPainter
{
    static readonly string[] SideNames = ["above", "", "to the right", "", "below", "", "to the left"];

    readonly TmxMap map;
    readonly TerrainTiles tiles;
    readonly TerrainDrawing drawing;
    readonly Dictionary<int, char> drawn;
    readonly Dictionary<string, uint[]> cells;
    readonly uint[] old;
    /// <summary>The cells that no tile fits, by what they need.</summary>
    readonly Dictionary<string, List<int>> missing = [];
    /// <summary>The cells that got a tile without the inner corner.</summary>
    readonly List<int> plain = [];
    /// <summary>The cells that got a mirrored tile, since no plain one fits, with their roles.</summary>
    readonly Dictionary<int, TerrainRole> mirrored = [];
    /// <summary>The cells that take one of several tiles as the example has them, and those that got one of several, with what it was picked by.</summary>
    readonly Dictionary<int, (MixRole From, uint[] Gids)> open = [];
    readonly Dictionary<int, (TerrainRole Role, MixRole? From)> mixed = [];
    readonly bool decorates;
    /// <summary>The cells where hardly any of the terrain is seen.</summary>
    int[] thin = [];
    readonly List<string> notes = [];
    readonly TerrainField before, after;

    uint[] Art => cells[tiles.Layer];

    TerrainPainter(TmxMap map, TerrainTiles tiles, Func<TerrainTiles, TerrainDrawing> draw, bool decorates = false)
    {
        (this.map, this.tiles, drawing, this.decorates) = (map, tiles, draw(tiles), decorates);
        drawn = drawing.Cells;
        cells = tiles.Others.Prepend(tiles.Layer).ToDictionary(n => n, n => map.FindLayer(n).Gids.ToArray());
        old = [.. Art];
        before = new(map.Width, map.Height, [.. old.Select(tiles.Has)], [.. old.Select(tiles.SlopeOf)], tiles);
        after = before.Copy();
    }

    /// <param name="draw">Gives the shape. It can depend on which of the map's tiles are this terrain, which grows with tiles from other places.</param>
    /// <param name="decorates">Whether new ground gets what stands on the example's.</param>
    public static string Paint(TmxMap map, TerrainTiles tiles, Func<TerrainTiles, TerrainDrawing> draw, MapEditor editor, bool decorates)
    {
        var painter = new TerrainPainter(map, tiles, draw, decorates);
        try { painter.Paint(); }
        catch (CliError e) when (e is SlopeRefusal or LooseRefusal) { throw new CliError(e.Message + painter.Nearest()); }
        if (painter.Lacking > 0)
        {
            // Another place in the map can have what the example lacks. As few as have everything.
            var used = new List<(CellBox Box, string Layer)>();
            while (painter.Lacking > 0)
            {
                var best = tiles.Places.Value.Except(used).Select(p => (Place: p, Painter: TryWith([.. used, p]))).Where(p => p.Painter != null).OrderBy(p => p.Painter!.Lacking).FirstOrDefault();
                if (best.Painter == null || best.Painter.Lacking >= painter.Lacking) break;
                used.Add(best.Place);
                painter = best.Painter;
            }
            if (painter.missing.Count > 0) throw painter.Missing(used, tiles);
            if (used.Count > 0) painter.notes.Insert(0, $"the example lacks some of the tiles, which came from {string.Join(" and ", used.Select(Name))}");
        }
        return string.Join("\n", [editor.SetCells(painter.cells), .. painter.tiles.Describe(), .. painter.drawing.Notes, .. painter.notes]);

        // Null when the place turns out to have other terrain.
        TerrainPainter? TryWith((CellBox Box, string Layer)[] places)
        {
            try
            {
                var more = new TerrainPainter(map, tiles.With!(places), draw, decorates);
                more.Paint();
                return more;
            }
            catch (CliError) { return null; }
        }
    }

    /// <summary>A drawing that has tiles, for the message that refuses this one.</summary>
    string Nearest() => new NearestDrawing(map, drawing, tried =>
    {
        var painter = new TerrainPainter(map, tiles, _ => tried);
        painter.Paint();
        return [.. painter.missing.Values.SelectMany(m => m), .. painter.thin];
    }).Find() is { } found ? $"\nThe nearest shape that it has tiles for, instead of --draw, --profile, --box and --erase:\n{found.Show()}" : "";

    static string Name((CellBox Box, string Layer) place) => $"{place.Box} on {Text.Quote(place.Layer)}";

    /// <summary>How much there is that another place in the map may have. A cell without a tile is worse than one whose tile lacks the inner corner.</summary>
    int Lacking => missing.Values.Sum(m => m.Count) * map.Width * map.Height * 2 + plain.Count + mirrored.Count;

    /// <param name="first">The terrain without the tiles from other places.</param>
    CliError Missing(List<(CellBox Box, string Layer)> used, TerrainTiles first) => new($"{tiles.Name} has no tile for these cells:\n{string.Join("\n", missing.Select(m => $"  {m.Key}\n{Rows(m.Value)}"))}\n" +
        (used.Count == 0 ? "" : $"That is with the tiles from {string.Join(" and ", used.Select(Name))}. ") +
        $"{tiles.Remedy(missing.Keys.First())}, or draw the shape so that it isn't needed{Beside([.. missing.Values.SelectMany(m => m)])}. \"tmxcli terrain --help\" explains the roles{string.Concat(tiles.LeftOut.Select(l => $"\n{l}"))}{Nearest()}" +
        (missing.Keys.Any(k => k.Contains("inner-")) && AsBlocks(first, join: true) is { } blocks ? $"\nWithout those inner corners it can be made of blocks, which get the plain inside there. These lines for \"tmxcli batch\" do that:\n{blocks}" : ""));

    /// <summary>Lines that paint the shape as blocks, or null when it has slopes, erases cells or can't be made of any.</summary>
    string? AsBlocks(TerrainTiles terrain, bool join) => drawing.Open == Sides.None && drawn.Values.All(d => d == '#') ? terrain.AsBlocks?.Invoke([.. drawn.Keys], tiles.InUse, join) : null;

    void Paint()
    {
        foreach (var (i, what) in drawn) (after.Ground[i], after.Slopes[i]) = (what != '-', 0);
        after.Open(drawn.Keys, drawing.Open);
        BuildSlopes('/');
        BuildSlopes('\\');
        foreach (var loose in drawn.Keys.Where(i => after.Slopes[i] != 0).SelectMany(i => after.LooseSides(i).Select(d => (Cell: i, Side: d))).GroupBy(l => l.Side))
            throw new LooseRefusal($"these slopes need terrain {SideNames[loose.Key]}, since they are solid there; draw # or another slope next to them:\n{Rows(loose.Select(l => l.Cell))}", [.. loose.Select(l => after.Next(l.Cell, l.Side)).OfType<int>()]);

        var touched = drawn.Keys.Concat(drawn.Keys.SelectMany(i => Enumerable.Range(0, 8).Select(d => after.Next(i, d)).OfType<int>())).Distinct().Order().ToArray();
        var unclear = new List<int>();
        foreach (var i in touched.Where(i => after.Ground[i] && after.Slopes[i] == 0))
        {
            var need = after.NeedAt(i);
            var isDrawn = drawn.ContainsKey(i);
            var was = before.Ground[i] && before.Slopes[i] == 0 ? before.NeedAt(i) : (TerrainNeed?)null;
            if (!isDrawn && was == need && !IsApart(i, need.Role)) continue;
            SetCompanions(i, tiles.CompanionsOf(need.Role), isDrawn ? null : tiles.CompanionsOf(was!.Value.Role));
            var all = tiles.For(need, out var withoutCorner, out var isMirrored);
            var choices = BestFor(all, i, need.Role);
            if (withoutCorner && choices.Count > 0) plain.Add(i);
            var sides = new[] { 0, 2, 4, 6 }.Where(d => !need.Role.Reaches(d) && after.Next(i, d) is { } next && old[next] == 0).ToArray();
            if (choices.Count > 0 && sides.Select(d => tiles.InTheOpen(need.Role, d, old, after.Next(i, d)!.Value)).FirstOrDefault(o => o.Count > 0) is { } inTheOpen) (choices, isMirrored) = (BestFor(inTheOpen, i, need.Role), true);
            else if (sides.Any(d => tiles.IsUnclear(need.Role, d))) unclear.Add(i);
            if (isMirrored) mirrored[i] = need.Role;
            if (choices.Any(c => c.Gid == old[i]) || (was == need && all.Any(c => c.Gid == old[i]) && before.Around(i).SequenceEqual(after.Around(i)))) continue;
            if (choices.Count == 0) (missing.TryGetValue($"{need}", out var list) ? list : missing[$"{need}"] = []).Add(i);
            else
            {
                var from = need.Slope != 0 ? null : tiles.MixOf(withoutCorner ? need.Role with { Inner = 0 } : need.Role, isMirrored);
                if (from != null || choices.Count(c => c.Weight > 0) > 1) mixed[i] = (need.Role, from);
                if (from != null) open[i] = (from, [.. choices.Select(c => c.Gid)]);
                else Art[i] = Pick(choices, i);
            }
        }
        if (missing.Count > 0) return;
        foreach (var i in touched.Where(i => after.Slopes[i] != 0 && drawn.ContainsKey(i)))
        {
            SetCompanions(i, tiles.CompanionsOfSlope(after.Slopes[i]), null);
            Art[i] = after.Slopes[i];
        }
        Mix();
        Erase();
        Decorate();
        thin = tiles.Thin.Find(after, Art, drawn.Keys);
        var mixes = mixed.GroupBy(m => (m.Value.Role, m.Value.From)).Where(g => g.Select(m => Art[m.Key]).Distinct().Count() > 1).ToArray();
        if (mixes.Length > 0) notes.Add($"mixed these tiles:\n{string.Join("\n", mixes.Select(g => $"  {g.Key.Role}, {tiles.MixReason(g.Key.From)}: {Counts(g.Select(m => Art[m.Key]))}"))}");
        var painted = touched.Where(i => after.Ground[i] && after.Slopes[i] == 0 && Art[i] != old[i]).Select(i => after.NeedAt(i).Role).ToHashSet();
        if (tiles.WithoutRole.Where(t => painted.Contains(t.Role)).ToArray() is { Length: > 0 } others)
            notes.Add($"the map also has these tiles in the middle of it, which weren't used since they have no role: {string.Join(", ", others.OrderByDescending(t => t.Count).Take(5).Select(t => $"{map.TileName(t.Gid)} x{t.Count} as {t.Role}"))}. If they are the same terrain, {tiles.Include}");
        if (thin.Length > 0) notes.Add($"hardly any of the terrain is seen here, since its edge tiles are mostly the ground around it; look, and make it a row or column thicker there or leave it out:\n{Rows(thin)}");

        // What the erased cells got is the ground around the terrain.
        var erased = drawn.Where(d => d.Value == '-').Select(d => d.Key).ToHashSet();
        var gone = erased.Select(i => Art[i]).ToHashSet();
        var unknown = drawing.Unknown.Distinct().Order().Where(i => !drawn.ContainsKey(i) && Art[i] != 0 && !gone.Contains(Art[i]) && Enumerable.Range(0, 8).Any(d => after.Next(i, d) is { } next && erased.Contains(next))).ToArray();
        if (unknown.Length > 0) notes.Add($"left these other tiles beside the cleared cells: {string.Join(", ", unknown.Select(i => map.TileName(Art[i])).Distinct())}. If they are the same terrain, {tiles.Include}:\n{Rows(unknown)}");

        var covered = drawn.Keys.Where(i => after.Ground[i] && old[i] != 0 && !before.Ground[i]).ToArray();
        if (covered.Length > 0) notes.Add($"replaced {covered.Length} cells of other tiles: {string.Join(", ", covered.GroupBy(i => old[i]).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{map.TileName(g.Key)} x{g.Count()}"))}");
        // The ground is what there is much of here. The rest is part of something, which can be made of a tile that is ground elsewhere.
        var around = touched.Where(i => !before.Ground[i]).ToArray();
        var ground = around.GroupBy(i => old[i]).Where(g => g.Count() * 4 >= around.Length).Select(g => g.Key).ToHashSet();
        if (covered.Where(i => !ground.Contains(old[i])).ToArray() is { Length: > 0 } holes) notes.Add($"these of them weren't the ground that is around here but may be part of something, such as a shadow, that has a hole now; look, and move the shape if so:\n{Rows(holes)}");
        var behind = map.Layers.SkipWhile(l => l.Name != tiles.Layer).Skip(1).Where(l => l.Visible && l.MovesWithMap)
            .Select(l => (l.Name, Cells: drawn.Keys.Where(i => after.Ground[i] && !before.Ground[i] && l.Gids[i] != 0).ToArray())).Where(l => l.Cells.Length > 0).ToArray();
        if (behind.Length > 0) notes.Add($"what is on {string.Join(" and ", behind.Select(l => Text.Quote(l.Name)))} stays in front of it here:\n{Rows(behind.SelectMany(l => l.Cells))}");
        if (plain.Count > 0) notes.Add($"it has no tiles for inner corners, so these got the tile without one:\n{Rows(plain)}" +
            (tiles.Seams.Count > 0 && AsBlocks(tiles, join: false) is { } blocks ? $"\nthe example has separate blocks there instead, each with its own edges, as at {tiles.Seams[0] % map.Width},{tiles.Seams[0] / map.Width}. These lines for \"tmxcli batch\" paint the shape that way:\n{blocks}" : ""));
        if (mirrored.Count > 0) notes.Add($"no plain tile fits here, so these got mirrored ones, {tiles.MirrorReason}:\n{string.Join("\n", mirrored.GroupBy(m => (m.Value, Art[m.Key])).Select(g => $"  {map.TileName(g.Key.Item2)} for {g.Key.Value}\n{Rows(g.Select(m => m.Key))}"))}");
        if (unclear.Count > 0) notes.Add($"the example shows these edges only against other tiles, so they may not look like an edge here; check them, or add a --like that has them in the open:\n{Rows(unclear)}");
        if (WithOtherCollision() is { Length: > 0 } unlike) notes.Add($"the same terrain with other collision is beside it here. The art joins, so no edge is seen where the collision changes; to keep the two apart, paint on another layer with --to-layer:\n{Rows(unlike)}");
        var broken = touched.Where(i => !drawn.ContainsKey(i) && after.LooseSides(i).Except(before.LooseSides(i)).Any()).ToArray();
        if (broken.Length > 0) notes.Add($"these slopes were left as they are, but lost the terrain they lead to or stand on; draw them again or erase them:\n{Rows(broken)}");
        var buried = drawn.Keys.Where(i => after.Slopes[i] != 0 && after.Next(i, 0) is { } top && after.Ground[top] && after.Slopes[top] == 0).ToArray();
        if (buried.Length > 0) notes.Add($"there is terrain right above these slopes; draw - there to clear it:\n{Rows(buried)}");
    }

    string Counts(IEnumerable<uint> gids) => string.Join(", ", gids.GroupBy(g => g).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => $"{map.TileName(g.Key)} x{g.Count()}"));

    /// <summary>Gives the cells that have a choice their tiles. A tile that stays beside them but is a part of something, such as half a stone whose other half goes, is picked anew too.</summary>
    void Mix()
    {
        var changed = new Queue<int>(Enumerable.Range(0, old.Length).Where(i => open.ContainsKey(i) || Art[i] != old[i]));
        while (changed.TryDequeue(out var cell))
            foreach (var d in new[] { 0, 2, 4, 6 })
                if (after.Next(cell, d) is { } next && !open.ContainsKey(next) && Art[next] == old[next] && FromAt(next) is { } from
                    && from.Mix.IsCut(from.Role, Art[next], (d + 4) % 8, !after.Ground[cell] ? [] : open.TryGetValue(cell, out var known) && known.From == from ? known.Gids : [Art[cell]]))
                {
                    open[next] = (from, [.. BestFor(tiles.For(new(from.Role, 0), out _, out _), next, from.Role).Select(c => c.Gid)]);
                    mixed[next] = (from.Role, from);
                    changed.Enqueue(next);
                }
        foreach (var (cell, gid) in TileMixer.Fill(map.Width, open, (cell, d) => after.Next(cell, d) is not { } next ? null : !after.Ground[next] ? (0, null) : (Art[next], FromAt(next)))) Art[cell] = gid;

        MixRole? FromAt(int cell) => after.Ground[cell] && after.Slopes[cell] == 0 && after.NeedAt(cell) is { Slope: 0 } need ? tiles.MixOf(need.Role, false) : null;
    }

    /// <summary>Puts what stands on the example's ground on what is new, or says that there is something.</summary>
    void Decorate()
    {
        var tops = drawn.Keys.Where(i => i >= map.Width && HasTop(after, i) && !HasTop(before, i)).Select(i => i - map.Width).ToHashSet();
        if (tops.Count == 0 || tiles.Standing.Value is not { Length: > 0 } standing)
        {
            if (decorates) notes.Add(tops.Count == 0 ? "--decorate: there is no new ground to put anything on" : "--decorate: nothing that is one cell high and has no collision or type stands on the ground that it was learned from");
            return;
        }
        if (!decorates)
        {
            notes.Add($"on the ground that it was learned from stand {string.Join(", ", standing.Select(s => $"{Counts(s.Mix.All(TerrainTiles.Top).Where(g => g != 0))} on {Text.Quote(s.Layer)}"))}; --decorate puts such on the new ground too");
            return;
        }
        foreach (var (name, mix) in standing)
        {
            if (map.Layers.All(l => l.Name != name)) { notes.Add($"--decorate: the map has no layer {Text.Quote(name)}, so what stands there was left out"); continue; }
            if (!cells.TryGetValue(name, out var layer)) cells[name] = layer = [.. map.FindLayer(name).Gids];
            var from = new MixRole(mix, TerrainTiles.Top);
            uint[] all = [.. mix.All(TerrainTiles.Top).Distinct()];
            var free = tops.Where(i => layer[i] == 0 && !after.Ground[i] && tiles.IsClear(i)).ToDictionary(i => i, _ => (from, all));
            var put = TileMixer.Fill(map.Width, free, (cell, d) => d is 0 or 4 || after.Next(cell, d) is not { } next ? null : (layer[next], null)).Where(p => p.Value != 0).ToArray();
            foreach (var (cell, gid) in put) layer[cell] = gid;
            notes.Add(put.Length == 0 ? $"--decorate: nothing came on {Text.Quote(name)}, since the ground is short and there is little on that it was learned from" : $"put on the new ground, on {Text.Quote(name)}: {Counts(put.Select(p => p.Value))}");
        }

        static bool HasTop(TerrainField field, int cell) => field.Ground[cell] && field.Slopes[cell] == 0 && field.NeedAt(cell).Role.Open.HasFlag(Sides.Top);
    }

    /// <summary>Whether a cell beside the drawing has a tile with an edge toward a drawn cell where the terrain goes on. It can have been wrong before, as grass that was left below a platform.</summary>
    bool IsApart(int cell, TerrainRole role)
    {
        var has = tiles.RolesOf(old[cell]);
        return has.Length > 0 && new[] { 0, 2, 4, 6 }.Any(d => role.Reaches(d) && after.Next(cell, d) is { } next && drawn.ContainsKey(next) && has.All(r => !r.Reaches(d)));
    }

    /// <summary>The cells of the same terrain beside the drawing that have another kind of collision than the painted one.</summary>
    int[] WithOtherCollision() => [.. drawn.Keys.Where(i => after.Ground[i]).SelectMany(i => new[] { 0, 2, 4, 6 }.Select(d => after.Next(i, d)).OfType<int>()).Distinct()
        .Where(i => !drawn.ContainsKey(i) && after.Ground[i] && after.Slopes[i] == 0 && tiles.CompanionsOf(after.NeedAt(i).Role).Where((gid, l) => KindOf(gid) != KindOf(cells[tiles.Others[l]][i])).Any())];

    string? KindOf(uint gid) => gid == 0 ? null : map.TypeOf(gid) ?? map.TileName(gid);

    /// <summary>Names the tiles beside cells that may be the same terrain although it doesn't have them. On a filled layer they are the ground around it.</summary>
    string Beside(int[] missing)
    {
        var others = missing.SelectMany(i => new[] { 0, 2, 4, 6 }.Select(d => after.Next(i, d)).OfType<int>()).Where(n => old[n] != 0 && !after.Ground[n]).Select(n => map.TileName(old[n])).Distinct().ToArray();
        return others.Length == 0 || !old.Contains(0u) ? "" : $". If {string.Join(", ", others)} beside them {(others.Length == 1 ? "is" : "are")} the same terrain, {tiles.Include}";
    }

    /// <summary>Sets what goes with a cell on the other layers.</summary>
    /// <param name="usual">What the terrain there usually had before, for a cell beside the drawing. Anything else there stays.</param>
    void SetCompanions(int cell, uint[] wanted, uint[]? usual)
    {
        for (var l = 0; l < wanted.Length; l++)
        {
            var layer = cells[tiles.Others[l]];
            var isOwn = tiles.IsCompanion(l, layer[cell]);
            if (usual != null ? layer[cell] == usual[l] : before.Ground[cell] ? isOwn || layer[cell] == 0 : wanted[l] != 0) layer[cell] = wanted[l];
        }
    }

    /// <summary>Empties the cells, or gives them the ground around the terrain on a layer that is filled.</summary>
    void Erase()
    {
        int[] erased = [.. drawn.Where(d => d.Value == '-' && before.Ground[d.Key]).Select(d => d.Key)];
        if (erased.Length == 0) return;
        var (piece, seen, around) = (new Queue<int>(erased), erased.ToHashSet(), new Dictionary<int, uint>());
        while (piece.TryDequeue(out var cell))
            foreach (var next in Enumerable.Range(0, 8).Select(d => before.Next(cell, d)).OfType<int>())
                if (!before.Ground[next]) around[next] = old[next];
                else if (seen.Add(next)) piece.Enqueue(next);
        var ground = around.Values.GroupBy(g => g).MaxBy(g => g.Count())?.Key ?? 0;
        foreach (var i in erased)
        {
            Art[i] = ground;
            for (var l = 0; l < tiles.Others.Length; l++)
                if (cells[tiles.Others[l]] is var layer && tiles.IsCompanion(l, layer[i])) layer[i] = 0;
        }
        if (ground != 0) notes.Add($"the erased cells got {map.TileName(ground)}, the most common tile around the terrain");
    }

    /// <summary>Finds the tiles for the slopes drawn with a character. Each connected piece is one slope, from the bottom of a cell to the top of one.</summary>
    void BuildSlopes(char what)
    {
        var rises = what == '/';
        var forward = rises ? 1 : -1;
        var choices = tiles.SlopeChoices(rises).ToArray();
        var rest = drawn.Where(d => d.Value == what).Select(d => (X: d.Key % map.Width, Y: d.Key / map.Width)).ToHashSet();
        var (w, h) = (map.TileWidth, map.TileHeight);
        var close = SlopeGaps.Close(w, h);
        while (rest.Count > 0)
        {
            var slope = new HashSet<(int X, int Y)>();
            var open = new Queue<(int X, int Y)>([rest.OrderBy(c => c.Y).ThenBy(c => c.X).First()]);
            while (open.TryDequeue(out var c))
                if (rest.Remove(c))
                {
                    slope.Add(c);
                    foreach (var (_, dx, dy) in BlockPainter.Around) open.Enqueue((c.X + dx, c.Y + dy));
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
            throw new SlopeRefusal($"{tiles.Name} has no slope tiles that go {direction} over the {slope.Count} {what} at {left},{top}, {right - left + 1} wide and {bottom - top + 1} high. " +
                (sizes.Count == 0 ? $"It has none that go {direction} at all" : $"It has them {string.Join(", ", sizes.Select(s => $"{s.Item1} wide and {s.Item2} high"))}; draw one of those, and repeat it a cell further and higher for a longer slope") +
                $". {tiles.Remedy("slope")}{string.Concat(SlopeGaps.Find([.. choices.Select(c => (map.TileName(c.Gid), Gid.FlipsOf(c.Gid) == 0 && map.TileOf(c.Gid).Tileset is { Source: not null } set ? SlopeGaps.PathFor(set.Details.File) : null, map.TileOf(c.Gid).Id, tiles.Slopes[c.Gid]))], w, h).Select(g => $"\n{g}"))}", slope, [.. paths.DistinctBy(p => string.Join(" ", p))]);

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

    /// <summary>
    /// Of tiles from an example, those that had the most alike around them, and those that look the same as one of them wherever the terrain goes on.
    /// An example can have more than one kind of inside, such as a row of its own at the bottom.
    /// </summary>
    IReadOnlyList<TileChoice> BestFor(IReadOnlyList<TileChoice> choices, int cell, TerrainRole role)
    {
        if (choices.Count < 2 || choices[0].Around == null) return choices;
        var here = after.Around(cell);
        var scores = choices.Select(c => c.Around!.Max(a => Enumerable.Range(0, 8).Sum(d => a[d] != here[d] ? 0 : d % 2 == 0 ? 3 : 1))).ToArray();
        var best = choices.Where((_, i) => scores[i] == scores.Max()).ToArray();
        int[] sides = [.. new[] { 0, 2, 4, 6 }.Where(role.Reaches)];
        return best.Length == choices.Count ? best : [.. choices.Where(c => best.Contains(c) || best.Any(b => tiles.Pixels.HaveSameEdges(b.Gid, c.Gid, sides)))];
    }

    /// <summary>The tile that is there already, then the picked one, then the others.</summary>
    IEnumerable<uint> InOrder(IEnumerable<TileChoice> choices, int cell)
    {
        var all = choices.ToArray();
        return all.Length == 0 ? [] : all.Select(c => c.Gid).Where(g => g == old[cell]).Append(Pick(all, cell)).Concat(all.Select(c => c.Gid)).Distinct();
    }

    /// <summary>Picks by weight. The same cell always gets the same tile, whatever else is painted.</summary>
    uint Pick(IReadOnlyList<TileChoice> choices, int cell) => choices[TileMixer.Pick([.. choices.Select(c => c.Weight)], cell, map.Width)].Gid;

    int Index((int X, int Y) c) => c.Y * map.Width + c.X;

    string Rows(IEnumerable<int> list) => BlockPainter.Rows(map, [.. list]);
}
