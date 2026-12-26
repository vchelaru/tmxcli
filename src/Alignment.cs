namespace TmxCli;

/// <summary>Finds which column and row of an older map each one of a map was, also after some were inserted or cut off.</summary>
class Alignment
{
    readonly TmxMap old;
    readonly int[] columns, rows;

    public Alignment(TmxMap map, TmxMap old)
    {
        this.old = old;
        (columns, rows) = (Same(map.Width, old.Width), Same(map.Height, old.Height));
        if (map.Width == old.Width && map.Height == old.Height) return;
        // By name, since layers can be added too. Tiles are compared by name, since maps number them differently.
        var pairs = map.Layers.Join(old.Layers, l => l.Name, l => l.Name, (n, o) => (New: Names(map, n), Old: Names(old, o))).ToArray();
        if (map.Width != old.Width)
            columns = map.Height == old.Height ? Match(map.Width, old.Width, AlikeColumns)
                // While the rows are unknown too, columns with the same tiles are alike wherever these are.
                : Match(map.Width, old.Width, (x, was) => pairs.Sum(p => Common(Enumerable.Range(0, map.Height).Select(y => p.New[y * map.Width + x]), Enumerable.Range(0, old.Height).Select(y => p.Old[y * old.Width + was]))));
        if (map.Height == old.Height) return;
        rows = Match(map.Height, old.Height, (y, was) => pairs.Sum(p => Enumerable.Range(0, map.Width).Count(x => columns[x] >= 0 && IsSame(p.New[y * map.Width + x], p.Old[was * old.Width + columns[x]]))));
        if (map.Width != old.Width) columns = Match(map.Width, old.Width, AlikeColumns);

        int AlikeColumns(int x, int was) => pairs.Sum(p => Enumerable.Range(0, map.Height).Count(y => rows[y] >= 0 && IsSame(p.New[y * map.Width + x], p.Old[rows[y] * old.Width + was])));
    }

    /// <summary>The cells of the old map that a cell was, or for a new one those it continues: the closest old ones on both sides.</summary>
    public IEnumerable<int> Before(int x, int y) => from row in Closest(rows, y) from column in Closest(columns, x) select row * old.Width + column;

    static IEnumerable<int> Closest(int[] lines, int at) => lines[at] >= 0 ? [lines[at]] : lines[..at].Reverse().Where(l => l >= 0).Take(1).Concat(lines[at..].Where(l => l >= 0).Take(1));

    static int[] Same(int count, int old) => [.. Enumerable.Range(0, count).Select(i => i < old ? i : -1)];

    static string[] Names(TmxMap map, Layer layer)
    {
        var names = layer.Gids.Distinct().ToDictionary(g => g, map.TileName);
        return [.. layer.Gids.Select(g => names[g])];
    }

    static bool IsSame(string a, string b) => a == b && a != "empty";

    static int Common(IEnumerable<string> a, IEnumerable<string> b)
    {
        var counts = b.CountBy(t => t).ToDictionary();
        return a.CountBy(t => t).Where(t => t.Key != "empty").Sum(t => Math.Min(t.Value, counts.GetValueOrDefault(t.Key)));
    }

    /// <summary>The old line of each new one, or -1, in order, so that the pairs are alike in as many cells as possible.</summary>
    static int[] Match(int count, int oldCount, Func<int, int, int> alike)
    {
        // An empty line is worth something too, so that as many lines as possible have a pair.
        var score = new int[count, oldCount];
        var best = new int[count + 1, oldCount + 1];
        for (var i = count - 1; i >= 0; i--)
            for (var j = oldCount - 1; j >= 0; j--)
            {
                score[i, j] = alike(i, j) * 4 + 1;
                best[i, j] = Math.Max(best[i + 1, j + 1] + score[i, j], Math.Max(best[i + 1, j], best[i, j + 1]));
            }
        var result = Enumerable.Repeat(-1, count).ToArray();
        for (var (i, j) = (0, 0); i < count && j < oldCount;)
            if (best[i, j] == best[i + 1, j + 1] + score[i, j]) result[i++] = j++;
            else if (best[i, j] == best[i + 1, j]) i++;
            else j++;
        return result;
    }
}
