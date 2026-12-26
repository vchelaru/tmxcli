namespace TmxCli;

/// <summary>Tells from the pixels along their edges which tile belongs under a slope, where the slope's art reaches into the next cell.</summary>
class SlopeSeams
{
    /// <summary>What a tile may leave of the seam that the plain inside makes there: to be taken for the right one, and to be sure of it.</summary>
    const double Better = 0.6, Sure = 0.4;
    /// <summary>Tiles that fit this much alike are versions of each other.</summary>
    const double Alike = 0.02;
    /// <summary>Colors this close to one of the plain inside are the plain inside.</summary>
    const double SameColor = 12;

    readonly TilesetArt art;
    readonly Dictionary<uint, SlopeTile> slopes;
    /// <summary>By slope, how badly the plain inside goes on below it.</summary>
    readonly Dictionary<uint, double> plain;
    /// <summary>The colors of the plain inside.</summary>
    readonly int[] inside;
    /// <summary>What about two pixels that don't match add to a seam. Less is no difference.</summary>
    readonly double slight;

    /// <param name="fill">The terrain's plain inside, which is under a slope that has no tile of its own there.</param>
    public SlopeSeams(TilesetArt art, Dictionary<uint, SlopeTile> slopes, uint fill)
    {
        (this.art, this.slopes, slight) = (art, slopes, 1.0 / Math.Max(art.TileWidth, art.TileHeight));
        inside = [.. (from y in Enumerable.Range(0, art.TileHeight) from x in Enumerable.Range(0, art.TileWidth) select art.Color(fill, x, y)).OfType<int>().Distinct()];
        // Where a slope comes in from below, the cell below it is another slope. Where it starts halfway up its side and no slope leads there, it is
        // a corner that is cut off, and the cell below it is the terrain's side.
        plain = slopes.Where(s => s.Value.Surface is { } surface && surface.Low.X < art.TileWidth / 8.0 && (surface.Low.Y >= art.TileHeight * 7 / 8.0 ||
            slopes.Values.Any(o => o.Rises == s.Value.Rises && o.Surface is { } before && before.High.X > art.TileWidth * 7 / 8.0 && Math.Abs(before.High.Y - surface.Low.Y) <= art.TileHeight / 8.0))).ToDictionary(s => s.Key, s => Of(s.Key, fill));
    }

    /// <summary>The slopes that look cut off above the plain inside.</summary>
    public uint[] Cut => [.. plain.Where(p => p.Value > slight).Select(p => p.Key).Order()];

    public bool IsBad(uint slope, uint tile) => plain.TryGetValue(slope, out var seam) && Of(slope, tile) > Math.Max(slight, Better * seam);

    /// <summary>Finds the tiles for slopes. A slope keeps those it has unless another one fits better.</summary>
    /// <param name="has">The slopes, with the tiles they have now.</param>
    /// <param name="candidates">Tiles by their ids. Each is tried mirrored too.</param>
    /// <returns>The slopes that go together with their tiles, mirrored ones with the flips on the id. Slopes with the same best tile, one mirrored or not, get the same tiles, since a tileset can't store it otherwise.</returns>
    public IEnumerable<(Dictionary<uint, uint[]> Tiles, bool IsSure)> Find(IReadOnlyDictionary<uint, uint[]> has, uint[] candidates)
    {
        var best = new Dictionary<uint, (uint Tile, double Seam)>();
        foreach (var (slope, tiles) in has)
        {
            var old = tiles.Select(t => (Tile: t, Seam: Of(slope, t))).OrderBy(t => t.Seam).ThenBy(t => t.Tile).Cast<(uint Tile, double Seam)?>().FirstOrDefault();
            if (!plain.TryGetValue(slope, out var without)) { if (old is { } o) best[slope] = o; continue; }
            // A mirrored tile only when it is clearly better.
            var found = Gid.Mirrored.SelectMany(flips => candidates.Select(t => t | flips)).Select(t => (Tile: t, Seam: Of(slope, t))).OrderBy(t => t.Seam + (Gid.FlipsOf(t.Tile) == 0 ? 0 : slight)).ThenBy(t => t.Tile).Cast<(uint Tile, double Seam)?>().FirstOrDefault();
            if (found is { } f && f.Seam <= Better * without && f.Seam < without - slight && !(old?.Seam <= f.Seam)) best[slope] = f;
            // Where the plain inside goes on without a seam, that is better than a tile that doesn't.
            else if (old is { } kept && (without > slight || !IsBad(slope, kept.Tile))) best[slope] = kept;
        }
        var taken = best.Values.Select(b => Gid.WithoutFlips(b.Tile)).ToHashSet();
        foreach (var group in best.GroupBy(b => b.Value.Tile & ~Gid.H).ToArray())
        {
            // The other tiles too are the other way around under the slopes where the best one is.
            uint For(uint slope, uint tile) => tile ^ (best[slope].Tile & Gid.H);
            var had = group.SelectMany(s => has[s.Key].Select(t => For(s.Key, t)));
            var more = new List<uint>();
            foreach (var tile in Gid.Mirrored.SelectMany(flips => candidates.Select(t => t | flips)).Concat(had).Distinct())
                if (!taken.Contains(Gid.WithoutFlips(tile)) && group.All(s => IsVersion(s.Key, For(s.Key, tile), s.Value)))
                {
                    more.Add(tile);
                    taken.Add(Gid.WithoutFlips(tile));
                }
            yield return (group.ToDictionary(s => s.Key, s => (uint[])[s.Value.Tile, .. more.Select(t => For(s.Key, t))]), group.All(s => s.Value.Seam <= Math.Max(slight, Sure * plain.GetValueOrDefault(s.Key))));
        }

        // One that was there beside the best stays, unless it is clearly worse.
        bool IsVersion(uint slope, uint tile, (uint Tile, double Seam) than) => Of(slope, tile) is var seam &&
            (has[slope].Contains(than.Tile) ? has[slope].Contains(tile) && (!IsBad(slope, tile) || than.Seam > Better * seam) : seam <= than.Seam + Alike);
    }

    /// <summary>How badly a tile goes on below a slope, beside the slope that comes before it, and into the plain inside around it.</summary>
    double Of(uint slope, uint tile)
    {
        var (w, h) = (art.TileWidth, art.TileHeight);
        var shape = slopes[slope];
        if (shape.Surface is not var (low, high)) return 0;
        var ends = Odd(w, x => Color(tile, x, h - 1));
        // Where the slope leaves at the top, the next one is a row up, so the ground beside the tile is plain.
        if (high.X > w * 7 / 8.0 && high.Y < h / 8.0) ends = Math.Max(ends, Odd(h, y => Color(tile, shape.Rises ? w - 1 : 0, y)));
        return Math.Max(ends, Above(slope, tile, shape, low, high));
    }

    int? Color(uint tile, int x, int y) => art.Color(Gid.WithoutFlips(tile), (tile & Gid.H) != 0 ? art.TileWidth - 1 - x : x, (tile & Gid.V) != 0 ? art.TileHeight - 1 - y : y);

    /// <summary>How much of a row or column of pixels doesn't look like the plain inside.</summary>
    double Odd(int length, Func<int, int?> pixels) => Enumerable.Range(0, length).Average(i => pixels(i) is { } color && IsInside(color) ? 0 : 1);

    double Above(uint slope, uint tile, SlopeTile shape, (double X, double Y) low, (double X, double Y) high)
    {
        var (w, h) = (art.TileWidth, art.TileHeight);
        // A row further down the picture is moved toward the slope's low side.
        var run = (high.X - low.X) / (low.Y - high.Y) * (shape.Rises ? -1 : 1);
        var below = Seam(w, x => art.Color(slope, x, h - 1), x => Color(tile, x, 0), run);
        // Where it starts at the bottom of its cell, the one before it ends beside the tile. A steady slope follows itself.
        if (low.Y < h * 7 / 8.0) return below;
        var before = slopes.Where(s => s.Value.Rises == shape.Rises && s.Value.Surface is { } o && o.High.X > w * 7 / 8.0 && o.High.Y < h / 8.0).Select(s => s.Key).ToArray();
        if (before.Contains(slope)) before = [slope];
        if (before.Length == 0) return below;
        var (from, to) = shape.Rises ? (w - 1, 0) : (0, w - 1);
        return (below + before.Min(b => Seam(h, y => art.Color(b, from, y), y => Color(tile, to, y), -1 / Math.Abs(run)))) / 2;
    }

    /// <summary>Compares two rows or columns of pixels that lie beside each other.</summary>
    /// <param name="shift">How far what is in the first has moved in the second.</param>
    double Seam(int length, Func<int, int?> first, Func<int, int?> second, double shift)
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

    bool IsInside(int color) => inside.Any(c => Apart(color, c) <= SameColor);

    /// <summary>From 0 for the same color to 1 for one that is clearly another. An edge against the plain inside is one, however muted it is, and the inside's own texture is none.</summary>
    double Distance(int a, int b) => (IsInside(a), IsInside(b)) switch
    {
        (true, true) => 0,
        (false, false) => Math.Min(1, Apart(a, b) / 150),
        _ => 1,
    };

    static double Apart(int a, int b)
    {
        var (r, g, blue) = ((a >> 16 & 255) - (b >> 16 & 255), (a >> 8 & 255) - (b >> 8 & 255), (a & 255) - (b & 255));
        return Math.Sqrt(r * r + g * g + blue * blue);
    }
}

/// <summary>Finds slopes whose shape misses the next one by a little, so that no slope can be made of them.</summary>
static class SlopeGaps
{
    /// <param name="all">What to call each, its .tsx file and id for the command that corrects it, and its shape. The file is null when a command can't.</param>
    /// <returns>A line for each end of a slope that is up to an eighth of a tile off, with the command after a slope's last one. Of two slopes that don't meet only the first is corrected.</returns>
    public static IEnumerable<string> Find(IEnumerable<(string Name, string? File, uint Id, SlopeTile Slope)> all, int width, int height)
    {
        var close = Close(width, height);
        var slopes = all.Where(s => s.Slope.Surface != null).ToArray();
        for (var i = 0; i < slopes.Length; i++)
        {
            var (name, file, id, slope) = slopes[i];
            var (low, high) = slope.Surface!.Value;
            var others = slopes.Where(s => s.Slope.Surface != null && s.Slope.Rises == slope.Rises).Select(s => s.Slope.Surface!.Value).ToArray();
            var points = slope.Shape.Points;
            // A surface enters and leaves at the sides or, when it is steep, at the bottom and the top.
            if (low.X <= close && Nearest(low.Y, [height, .. others.Where(o => o.High.X >= width - close).Select(o => o.High.Y)]) is { } start) yield return Correct(slope.Rises ? "left" : "right", low.Y, start);
            if (high.X >= width - close && Nearest(high.Y, [0, .. others.Where(o => o.Low.X <= close).Select(o => o.Low.Y)]) is { } end) yield return Correct(slope.Rises ? "right" : "left", high.Y, end);
            if (points == slope.Shape.Points) continue;
            slopes[i].Slope = new(TileShape.Of(points, width, height), width, height);
            if (file != null) yield return $"  correct it with: tmxcli tile {file} {file} --id {id} --polygon \"{string.Join(" ", points.Select(p => $"{Num.Format(p.X)},{Num.Format(p.Y)}"))}\"";

            string Correct(string side, double at, double wanted)
            {
                // The corner at that side moves. It can come to lie on another one.
                var x = side == "left" ? points.Min(p => p.X) : points.Max(p => p.X);
                points = [.. points.Select(p => p.X == x && p.Y == at ? (x, wanted) : p).Distinct()];
                return $"{name} is {Num.Format(Math.Abs(at - wanted))} pixels off at its {side} side: its surface is at y {Num.Format(at)}, and what it could join is at {Num.Format(wanted)}{(file == null ? ". Correct its --polygon with \"tmxcli tile\"" : "")}";
            }
        }

        // Null when it meets one, or none is near.
        double? Nearest(double y, double[] ends) => ends.MinBy(e => Math.Abs(e - y)) is var best && Math.Abs(best - y) is var gap && gap > close && gap <= height / 8.0 ? best : null;
    }

    /// <summary>A file as it is written in a command.</summary>
    public static string PathFor(string file) => Path.GetRelativePath(".", file).Replace('\\', '/') is var path && path.Contains(' ') ? $"\"{path}\"" : path;

    /// <summary>Shapes are drawn by hand, so their ends can be this much off.</summary>
    public static double Close(int width, int height) => Math.Max(0.5, Math.Min(width, height) / 32.0);
}
