namespace TmxCli;

/// <summary>Finds how a row or column of cells repeats around a place, so that more of it can be put in there.</summary>
static class Pattern
{
    /// <summary>How far to each side it looks for ground with odd tiles, and for a pattern that holds without exception.</summary>
    const int Reach = 16, FarReach = 32;
    /// <summary>The share of cells that may differ in ground with odd tiles here and there, such as cracks.</summary>
    const double Odd = 0.35;

    /// <param name="Cells">The new cells.</param>
    /// <param name="Period">After how many cells the pattern repeats.</param>
    /// <param name="IsSeam">Whether the pattern goes on differently after the new cells.</param>
    public record Fill(uint[] Cells, int Period, bool IsSeam = false);

    /// <summary>New cells that continue what is on both sides, or null when the sides don't belong to one pattern.</summary>
    public static Fill? Between(uint[] line, int at, int count)
    {
        // Of the patterns that go on through the place without exception, the one that holds the farthest, and of those the shortest. A
        // single tile only has to be on both sides. Marks on a road have to be there three times, since two of anything have some distance.
        var run = Enumerable.Range(1, FarReach * 2 / 3).Select(p => (Period: p, Run: RunOf(p))).Where(r => r.Run.From < at && r.Run.To > at && (r.Period == 1 || r.Run.To - r.Run.From >= 3 * r.Period))
            .OrderByDescending(r => r.Run.To - r.Run.From).ThenBy(r => r.Period).FirstOrDefault();
        if (run.Period > 0)
        {
            uint At(int offset) => line[run.Run.From + Mod(at - run.Run.From + offset, run.Period)];
            return new([.. Enumerable.Range(0, count).Select(At)], run.Period, Enumerable.Range(at, run.Run.To - at).Any(i => line[i] != At(i - at + count)));
        }

        var (from, to) = Around(line, at);
        if (!IsFilled(line, at) || Best(line, from, to, Enumerable.Range(1, Math.Min(at - from, to - at) / 2)) is var rough && (rough == 0 || Differences(line, from, to, rough) > Odd)) return null;
        // Two kinds of ground that meet here are not one with odd tiles.
        var unit = Usual(line, from, at, rough, at);
        return unit.SequenceEqual(Usual(line, at, to, rough, at)) ? Repeat(unit, count, 0) with { IsSeam = count % rough != 0 } : null;

        // The most cells around the place that all repeat after p cells.
        (int From, int To) RunOf(int p)
        {
            var (least, most) = (Math.Max(0, at - FarReach), Math.Min(line.Length, at + FarReach));
            var longest = (From: at, To: at);
            // Each pair of equal cells with the place between them can be in another run.
            for (var first = Math.Max(least, at - p); first < at && first + p < most; first++)
            {
                if (line[first] != line[first + p]) continue;
                var (start, end) = (first, first + 1);
                while (start > least && line[start - 1] == line[start - 1 + p]) start--;
                while (end + p < most && line[end] == line[end + p]) end++;
                if (end + p - start > longest.To - longest.From) longest = (start, end + p);
                first = end - 1;
            }
            return longest;
        }
    }

    static int Mod(int a, int b) => (a % b + b) % b;

    /// <summary>Tiles that are on both sides of the place but not in the new cells, although these are long enough to have them. The whole line counts, so a mark that comes far apart is found.</summary>
    public static uint[] Lacking(uint[] line, int at, uint[] cells)
    {
        // What stands at both ends of the line, as the walls of a room, goes on around the new cells.
        var (first, last) = (Array.FindIndex(line, cells.Contains), Array.FindLastIndex(line, cells.Contains));
        if (first >= 0 && first < at && last >= at) (line, at) = (line[first..(last + 1)], at - first);
        var ahead = line[at..].ToHashSet();
        return [.. line[..at].Distinct().Where(t => t != 0 && !cells.Contains(t) && ahead.Contains(t)
            && Array.IndexOf(line, t, at) - Array.LastIndexOf(line, t, at - 1) <= FarReach)];
    }

    /// <summary>New cells that continue only what is before the place, or only what is after it.</summary>
    public static Fill? Beside(uint[] line, int at, int count, bool before)
    {
        var (from, to) = before ? (Around(line, at).From, at) : (at, Around(line, at).To);
        var most = (to - from) / 2;
        var exact = Best(line, from, to, Enumerable.Range(1, most).Where(p => before ? Same(line, at - 2 * p, at - p, p) : Same(line, at, at + p, p)));
        var unit = exact > 0 ? line.AsSpan(before ? at - exact : at, exact).ToArray() : null;
        if (unit == null && Best(line, from, to, Enumerable.Range(1, most / 2)) is > 0 and var rough && !line[from..to].Contains(0u) && Differences(line, from, to, rough) <= Odd)
        {
            unit = Usual(line, from, to, rough, at);
            // What is common a few cells away isn't what goes on here.
            var near = Math.Min(to - from, Math.Max(4, 2 * rough));
            if (Enumerable.Range(before ? at - near : at, near).Count(i => line[i] != unit[Mod(i - at, rough)]) > near / 2) unit = null;
        }
        // What is after the place must follow the new cells without a seam.
        return unit == null ? null : Repeat(unit, count, before ? 0 : (unit.Length - count % unit.Length) % unit.Length);
    }

    /// <summary>Whether the line has no empty cells around a place, as ground has.</summary>
    public static bool IsFilled(uint[] line, int at) => at > 0 && at < line.Length && !line[Around(line, at).From..Around(line, at).To].Contains(0u);

    static (int From, int To) Around(uint[] line, int at) => (Math.Max(0, at - Reach), Math.Min(line.Length, at + Reach));

    static Fill Repeat(uint[] unit, int count, int phase) => new([.. Enumerable.Range(0, count).Select(i => unit[(i + phase) % unit.Length])], unit.Length);

    static bool Same(uint[] line, int a, int b, int length) => line.AsSpan(a, length).SequenceEqual(line.AsSpan(b, length));

    /// <summary>The length with the fewest differences, the shortest of those, or 0 when there is none.</summary>
    static int Best(uint[] line, int from, int to, IEnumerable<int> periods) => periods.OrderBy(p => Differences(line, from, to, p)).ThenBy(p => p).FirstOrDefault();

    /// <summary>The share of cells that differ from the cell one period later.</summary>
    static double Differences(uint[] line, int from, int to, int period) =>
        to - from <= period ? 1 : (double)Enumerable.Range(from, to - from - period).Count(i => line[i] != line[i + period]) / (to - from - period);

    /// <summary>The most common tile at each step of a pattern whose first step is at the place.</summary>
    static uint[] Usual(uint[] line, int from, int to, int period, int at) => [.. Enumerable.Range(0, period).Select(step =>
        Enumerable.Range(from, to - from).Where(i => (i - at + Reach * period) % period == step).GroupBy(i => line[i]).MaxBy(g => g.Count())!.Key)];
}
