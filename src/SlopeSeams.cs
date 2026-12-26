namespace TmxCli;

/// <summary>Tells from the pixels along their edges which tile belongs under a slope, where the slope's art reaches into the next cell.</summary>
class SlopeSeams
{
    /// <summary>A seam up to the first is good, and one up to the second passes when nothing else does. 0 is a perfect one and 1 has nothing in common.</summary>
    const double Good = 0.2, Fair = 0.3;
    /// <summary>Tiles that fit this much alike are versions of each other.</summary>
    const double Alike = 0.02;

    readonly TilesetArt art;
    readonly Dictionary<uint, SlopeTile> slopes;
    readonly Dictionary<uint, double> plain;
    /// <summary>The colors of the plain inside.</summary>
    readonly int[] inside;

    /// <param name="fill">The terrain's plain inside, which is under a slope that has no tile of its own there.</param>
    public SlopeSeams(TilesetArt art, Dictionary<uint, SlopeTile> slopes, uint fill)
    {
        (this.art, this.slopes) = (art, slopes);
        inside = [.. (from y in Enumerable.Range(0, art.TileHeight) from x in Enumerable.Range(0, art.TileWidth) select art.Color(fill, x, y)).OfType<int>().Distinct()];
        // Where a slope comes in from below, the cell below it is another slope.
        plain = slopes.Where(s => s.Value.Surface is { } surface && surface.Low.X < art.TileWidth / 8.0).ToDictionary(s => s.Key, s => Of(s.Key, fill));
    }

    /// <summary>The slopes that look cut off above the plain inside.</summary>
    public uint[] Cut => [.. plain.Where(p => p.Value > Good).Select(p => p.Key).Order()];

    public bool IsBad(uint slope, uint tile) => slopes.ContainsKey(slope) && Of(slope, tile) > Fair;

    /// <summary>Finds the tiles for slopes. Slopes with the same best tile get the same tiles, since a tileset can't store it otherwise.</summary>
    public IEnumerable<(uint[] Slopes, uint[] Tiles, bool IsSure)> Find(IEnumerable<uint> wanted, uint[] candidates)
    {
        var fits = wanted.Where(plain.ContainsKey).Select(s => (Slope: s, Seams: candidates.Select(c => (Tile: c, Seam: Of(s, c))).OrderBy(c => c.Seam).ThenBy(c => c.Tile).ToArray()))
            .Where(f => f.Seams.Length > 0 && f.Seams[0].Seam <= Fair && f.Seams[0].Seam < 0.6 * plain[f.Slope]).ToArray();
        var taken = fits.Select(f => f.Seams[0].Tile).ToHashSet();
        foreach (var group in fits.GroupBy(f => f.Seams[0].Tile))
        {
            uint[] versions = [.. candidates.Where(t => !taken.Contains(t) && group.All(f => f.Seams.First(c => c.Tile == t).Seam <= Math.Min(Good, f.Seams[0].Seam + Alike)))];
            taken.UnionWith(versions);
            yield return ([.. group.Select(f => f.Slope)], [group.Key, .. versions], group.All(f => f.Seams[0].Seam <= Good));
        }
    }

    /// <summary>How badly a tile goes on below a slope, beside the slope that comes before it, and into the plain inside around it.</summary>
    double Of(uint slope, uint tile)
    {
        var (w, h) = (art.TileWidth, art.TileHeight);
        var shape = slopes[slope];
        if (shape.Surface is not var (low, high)) return 0;
        var ends = Odd(w, x => art.Color(tile, x, h - 1));
        // Where the slope leaves at the top, the next one is a row up, so the ground beside the tile is plain.
        if (high.X > w * 7 / 8.0 && high.Y < h / 8.0) ends = Math.Max(ends, Odd(h, y => art.Color(tile, shape.Rises ? w - 1 : 0, y)));
        return Math.Max(ends, Above(slope, tile, shape, low, high));
    }

    /// <summary>How much of a row or column of pixels doesn't look like the plain inside.</summary>
    double Odd(int length, Func<int, int?> pixels) => Enumerable.Range(0, length).Average(i => pixels(i) is { } color ? inside.Min(c => Distance(color, c)) : 1);

    double Above(uint slope, uint tile, SlopeTile shape, (double X, double Y) low, (double X, double Y) high)
    {
        var (w, h) = (art.TileWidth, art.TileHeight);
        // A row further down the picture is moved toward the slope's low side.
        var run = (high.X - low.X) / (low.Y - high.Y) * (shape.Rises ? -1 : 1);
        var below = Seam(w, x => art.Color(slope, x, h - 1), x => art.Color(tile, x, 0), run);
        // Where it starts at the bottom of its cell, the one before it ends beside the tile. A steady slope follows itself.
        if (low.Y < h * 7 / 8.0) return below;
        var before = slopes.Where(s => s.Value.Rises == shape.Rises && s.Value.Surface is { } o && o.High.X > w * 7 / 8.0 && o.High.Y < h / 8.0).Select(s => s.Key).ToArray();
        if (before.Contains(slope)) before = [slope];
        if (before.Length == 0) return below;
        var (from, to) = shape.Rises ? (w - 1, 0) : (0, w - 1);
        return (below + before.Min(b => Seam(h, y => art.Color(b, from, y), y => art.Color(tile, to, y), -1 / Math.Abs(run)))) / 2;
    }

    /// <summary>Compares two rows or columns of pixels that lie beside each other.</summary>
    /// <param name="shift">How far what is in the first has moved in the second.</param>
    static double Seam(int length, Func<int, int?> first, Func<int, int?> second, double shift)
    {
        // Pixel art isn't exact to the pixel.
        var slack = Math.Max(1, length / 16);
        var (sum, count) = (0.0, 0);
        for (var i = 0; i < length; i++)
        {
            Compare(first, second, i, shift);
            Compare(second, first, i, -shift);
        }
        return count == 0 ? 0 : sum / count;

        void Compare(Func<int, int?> a, Func<int, int?> b, int at, double by)
        {
            var there = at + by;
            if (there < 0 || there > length - 1 || a(at) is not { } color) return;
            var (from, to) = (Math.Max(0, (int)Math.Round(there - slack)), Math.Min(length - 1, (int)Math.Round(there + slack)));
            sum += Enumerable.Range(from, to - from + 1).Min(i => b(i) is { } other ? Distance(color, other) : 1);
            count++;
        }
    }

    /// <summary>From 0 for the same color to 1 for one that is clearly another.</summary>
    static double Distance(int a, int b)
    {
        var (r, g, blue) = ((a >> 16 & 255) - (b >> 16 & 255), (a >> 8 & 255) - (b >> 8 & 255), (a & 255) - (b & 255));
        return Math.Min(1, Math.Sqrt(r * r + g * g + blue * blue) / 150);
    }
}

/// <summary>Finds slopes whose shape misses the next one by a little, so that no slope can be made of them.</summary>
static class SlopeGaps
{
    /// <param name="slopes">What to call each, and its shape.</param>
    /// <returns>A line for each end of a slope that is up to an eighth of a tile off.</returns>
    public static IEnumerable<string> Find(IReadOnlyCollection<(string Name, SlopeTile Slope)> slopes, int width, int height)
    {
        var close = Close(width, height);
        foreach (var (name, slope) in slopes.Where(s => s.Slope.Surface != null))
        {
            var (low, high) = slope.Surface!.Value;
            var others = slopes.Where(s => s.Slope.Surface != null && s.Slope.Rises == slope.Rises).Select(s => s.Slope.Surface!.Value).ToArray();
            // A surface enters and leaves at the sides or, when it is steep, at the bottom and the top.
            if (low.X <= close && Nearest(low.Y, [height, .. others.Where(o => o.High.X >= width - close).Select(o => o.High.Y)]) is { } start) yield return Line(name, slope.Rises ? "left" : "right", low.Y, start);
            if (high.X >= width - close && Nearest(high.Y, [0, .. others.Where(o => o.Low.X <= close).Select(o => o.Low.Y)]) is { } end) yield return Line(name, slope.Rises ? "right" : "left", high.Y, end);
        }

        string Line(string name, string side, double at, double wanted) => $"{name} is {Num.Format(Math.Abs(at - wanted))} pixels off at its {side} side: its surface is at y {Num.Format(at)}, and what it could join is at {Num.Format(wanted)}. Correct its --polygon with \"tmxcli tile\"";

        // Null when it meets one, or none is near.
        double? Nearest(double y, double[] ends) => ends.MinBy(e => Math.Abs(e - y)) is var best && Math.Abs(best - y) is var gap && gap > close && gap <= height / 8.0 ? best : null;
    }

    /// <summary>Shapes are drawn by hand, so their ends can be this much off.</summary>
    public static double Close(int width, int height) => Math.Max(0.5, Math.Min(width, height) / 32.0);
}
