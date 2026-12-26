namespace TmxCli;

/// <summary>A slope for which the terrain has no tiles.</summary>
/// <param name="Slope">Its cells.</param>
/// <param name="Paths">The slopes it does have in that direction, as the cells from the low end on.</param>
class SlopeRefusal(string message, IReadOnlyCollection<(int X, int Y)> slope, IReadOnlyList<(int X, int Y)[]> paths) : CliError(message)
{
    public IReadOnlyCollection<(int X, int Y)> Slope => slope;
    public IReadOnlyList<(int X, int Y)[]> Paths => paths;
}

/// <summary>Slopes that lack terrain in these cells beside them.</summary>
class LooseRefusal(string message, IReadOnlyCollection<int> cells) : CliError(message)
{
    public IReadOnlyCollection<int> Cells => cells;
}

/// <summary>Looks for the drawing with the fewest changed cells for which a terrain has all tiles.</summary>
class NearestDrawing(TmxMap map, TerrainDrawing drawing, Func<TerrainDrawing, IReadOnlyCollection<int>> lacking)
{
    /// <summary>Each try is a whole painting, so a drawing that is far from any that works isn't searched for long.</summary>
    const int MostTries = 150;

    /// <param name="lacking">Paints a drawing without saving it, and returns the cells that no tile fits.</param>
    /// <returns>The drawing, or null when none was found that is still much like the first.</returns>
    public TerrainDrawing? Find()
    {
        var open = new PriorityQueue<TerrainDrawing, int>();
        var seen = new HashSet<string>();
        var tries = 0;
        Add(drawing.Cells);
        while (open.TryDequeue(out var next, out _))
        {
            if (Variants(next) is not { } variants) return next;
            foreach (var cells in variants) Add(cells);
        }
        return null;

        void Add(Dictionary<int, char> cells)
        {
            var changed = cells.Keys.Union(drawing.Cells.Keys).Count(i => cells.GetValueOrDefault(i) != drawing.Cells.GetValueOrDefault(i));
            if (cells.Count == 0 || changed > Math.Max(3, drawing.Cells.Count / 2) || tries >= MostTries || !seen.Add(string.Join(",", cells.OrderBy(c => c.Key).Select(c => $"{c.Key}{c.Value}")))) return;
            tries++;
            open.Enqueue(new(map, cells) { Open = drawing.Open }, changed);
        }
    }

    /// <summary>The drawings that may be better than one, or null when it has all tiles.</summary>
    IEnumerable<Dictionary<int, char>>? Variants(TerrainDrawing tried)
    {
        int[] missing;
        try { missing = [.. lacking(tried)]; }
        catch (SlopeRefusal refusal) { return WithOtherSlopes(tried.Cells, refusal); }
        catch (LooseRefusal refusal) { return [With(tried.Cells, refusal.Cells, '#')]; }
        catch (CliError) { return []; }
        return missing.Length == 0 ? null : Groups(missing).SelectMany(group => new[] { With(tried.Cells, group.Where(i => tried.Cells.GetValueOrDefault(i) == '#'), null) }
            .Concat(BlockPainter.Around.Select(a => With(tried.Cells, group.Select(i => (X: i % map.Width + a.X, Y: i / map.Width + a.Y)).Where(c => IsInMap(c.X, c.Y)).Select(c => c.Y * map.Width + c.X).Where(i => tried.Cells.GetValueOrDefault(i, '-') == '-'), '#'))));
    }

    static Dictionary<int, char> With(Dictionary<int, char> cells, IEnumerable<int> at, char? what)
    {
        var copy = new Dictionary<int, char>(cells);
        foreach (var i in at)
            if (what is { } c) copy[i] = c;
            else copy.Remove(i);
        return copy;
    }

    bool IsInMap(int x, int y) => x >= 0 && y >= 0 && x < map.Width && y < map.Height;

    /// <summary>The cells in connected pieces.</summary>
    IEnumerable<int[]> Groups(int[] cells)
    {
        var rest = cells.ToHashSet();
        while (rest.Count > 0)
        {
            var (group, open) = (new List<int>(), new Queue<int>([rest.First()]));
            while (open.TryDequeue(out var i))
                if (rest.Remove(i))
                {
                    group.Add(i);
                    foreach (var (_, dx, dy) in BlockPainter.Around)
                        if (IsInMap(i % map.Width + dx, i / map.Width + dy)) open.Enqueue(i + dy * map.Width + dx);
                }
            yield return [.. group];
        }
    }

    /// <summary>The slope replaced with those that are as high, with the same high end.</summary>
    IEnumerable<Dictionary<int, char>> WithOtherSlopes(Dictionary<int, char> cells, SlopeRefusal refusal)
    {
        var what = cells[Index(refusal.Slope.First())];
        var forward = what == '/' ? 1 : -1;
        var (top, bottom) = (refusal.Slope.Min(c => c.Y), refusal.Slope.Max(c => c.Y));
        var end = refusal.Slope.Where(c => c.Y == top).MaxBy(c => c.X * forward);
        foreach (var path in refusal.Paths)
        {
            var high = path.Max(c => -c.Y) + 1;
            if ((bottom - top + 1) % high != 0) continue;
            // The next one starts a cell further and higher than the last one ends.
            var steps = Enumerable.Range(0, (bottom - top + 1) / high).SelectMany(n => path.Select(c => (X: c.X + n * (path[^1].X + 1), Y: c.Y - n * high))).ToArray();
            var slope = steps.Select(c => (X: end.X + (c.X - steps[^1].X) * forward, Y: top + c.Y - steps[^1].Y)).ToHashSet();
            if (!slope.All(c => IsInMap(c.X, c.Y))) continue;
            var copy = With(cells, refusal.Slope.Select(Index), null);
            // Ground that is missing below it is found by the next try.
            foreach (var c in slope) copy[Index(c)] = what;
            yield return copy;
        }
    }

    int Index((int X, int Y) c) => c.Y * map.Width + c.X;
}
