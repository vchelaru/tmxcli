namespace TmxCli;

/// <summary>Finds how a row or column of cells repeats around a place, so that more of it can be put in there.</summary>
static class Pattern
{
    /// <summary>How far to each side it looks, and the longest pattern it finds.</summary>
    const int Reach = 16;
    /// <summary>The share of cells that may differ in ground with odd tiles here and there, such as cracks.</summary>
    const double Odd = 0.35;

    /// <param name="Cells">The new cells.</param>
    /// <param name="Period">After how many cells the pattern repeats.</param>
    public record Fill(uint[] Cells, int Period);

    /// <summary>New cells that continue what is on both sides, or null when the sides don't belong to one pattern.</summary>
    public static Fill? Between(uint[] line, int at, int count)
    {
        var (from, to) = Around(line, at);
        var most = Math.Min(at - from, to - at);
        // The same cells right before and after the place. Of several lengths, the one that also holds farther away. Where a single tile
        // goes on, such as a road between its marks, a longer one must be there twice on each side, and otherwise twice on one side.
        var needed = most > 0 && line[at - 1] == line[at] ? 2 : 1;
        var exact = Best(line, from, to, Enumerable.Range(1, most).Where(p => Same(line, at - p, at, p) && (p == 1 || TwiceBefore(p) + TwiceAfter(p) >= needed)));
        if (exact > 0) return Repeat(line[(at - exact)..at], count, 0);

        if (!IsFilled(line, at) || Best(line, from, to, Enumerable.Range(1, most / 2)) is var rough && (rough == 0 || Differences(line, from, to, rough) > Odd)) return null;
        // Two kinds of ground that meet here are not one with odd tiles.
        var unit = Usual(line, from, at, rough, at);
        return unit.SequenceEqual(Usual(line, at, to, rough, at)) ? Repeat(unit, count, 0) : null;

        int TwiceBefore(int p) => at >= 2 * p && Same(line, at - 2 * p, at - p, p) ? 1 : 0;
        int TwiceAfter(int p) => at + 2 * p <= line.Length && Same(line, at, at + p, p) ? 1 : 0;
    }

    /// <summary>New cells that continue only what is before the place, or only what is after it.</summary>
    public static Fill? Beside(uint[] line, int at, int count, bool before)
    {
        var (from, to) = before ? (Around(line, at).From, at) : (at, Around(line, at).To);
        var most = (to - from) / 2;
        var exact = Best(line, from, to, Enumerable.Range(1, most).Where(p => before ? Same(line, at - 2 * p, at - p, p) : Same(line, at, at + p, p)));
        var unit = exact > 0 ? line.AsSpan(before ? at - exact : at, exact).ToArray() : null;
        if (unit == null && Best(line, from, to, Enumerable.Range(1, most / 2)) is > 0 and var rough && !line[from..to].Contains(0u) && Differences(line, from, to, rough) <= Odd)
            unit = Usual(line, from, to, rough, at);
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
