using StbImageSharp;

namespace TmxCli;

/// <summary>Checks that the pieces on a sheet start on the tile grid, before a tileset is made that would cut through them.</summary>
static class SheetGrid
{
    const int MaxGap = 8, Listed = 8;

    /// <returns>Notes to print.</returns>
    public static string[] Check(ImageResult image, int tileWidth, int tileHeight, int margin, int spacing)
    {
        var (background, isColor) = BackgroundOf(image);
        if (background == null) return [];
        var pieces = PiecesOf(image, background.Value, tileWidth, tileHeight);
        var off = pieces.Where(p => !Fits(p, margin, spacing)).ToArray();
        // One loose piece among many on the grid can be a decoration.
        if (off.Length > 0 && off.Length * 4 >= pieces.Count)
        {
            var other = (from s in Enumerable.Range(0, MaxGap + 1) from m in Enumerable.Range(0, MaxGap + 1) where pieces.All(p => Fits(p, m, s)) select (Margin: m, Spacing: s)).ToArray();
            throw new CliError($"{off.Length} of the {pieces.Count} separate pieces on the sheet don't start on a grid of {tileWidth}x{tileHeight} tiles with margin {margin} and spacing {spacing}:\n" +
                string.Join("\n", off.Take(Listed).Select(p => $"  {p.X},{p.Y},{p.Width},{p.Height}")) + (off.Length > Listed ? $"\n  and {off.Length - Listed} more" : "") + "\n" +
                (other.Length > 0
                    ? $"They all do with --margin {other[0].Margin} --spacing {other[0].Spacing}"
                    : "No margin and spacing fits them all, so make a sheet that is one grid first: cut out the pieces you need, given above as x,y,w,h in pixels, and put them " +
                      "side by side at multiples of the tile size, with no labels. \"pngcli sprite <sheet.png> <new.sprite> --box x,y,w,h\" and \"pngcli draw\" cut a piece out, \"pngcli place\" puts pieces together"));
        }
        return isColor ? [$"The image has no transparent pixels. If #{background:x6}, the color along its edges, is background, make it transparent in the PNG first (\"pngcli recolor\"): the game would draw it, and shapes and roles can't be suggested"] : [];

        bool Fits((int X, int Y, int, int) p, int m, int s) => p.X >= m && p.Y >= m && (p.X - m) % (tileWidth + s) == 0 && (p.Y - m) % (tileHeight + s) == 0;
    }

    /// <summary>What is between the pieces: -1 for transparent, or the color of most of the image's border when nothing is transparent.</summary>
    static (int? Background, bool IsColor) BackgroundOf(ImageResult image)
    {
        for (var i = 3; i < image.Data.Length; i += 4) if (image.Data[i] == 0) return (-1, false);
        var border = Enumerable.Range(0, image.Width).SelectMany(x => new[] { At(image, x, 0), At(image, x, image.Height - 1) })
            .Concat(Enumerable.Range(0, image.Height).SelectMany(y => new[] { At(image, 0, y), At(image, image.Width - 1, y) })).ToArray();
        var most = border.GroupBy(c => c).MaxBy(g => g.Count())!;
        return most.Count() * 2 > border.Length ? (most.Key, true) : (null, false);
    }

    static int At(ImageResult image, int x, int y)
    {
        var p = image.Data.AsSpan((y * image.Width + x) * 4, 4);
        return p[3] == 0 ? -1 : p[0] << 16 | p[1] << 8 | p[2];
    }

    /// <summary>The boxes of the connected pieces that have a whole tile of art in their top-left corner. Text, flowers and the like don't, and say nothing about the grid.</summary>
    static List<(int X, int Y, int Width, int Height)> PiecesOf(ImageResult image, int background, int tileWidth, int tileHeight)
    {
        var (width, height) = (image.Width, image.Height);
        var piece = new int[width * height];
        var result = new List<(int, int, int, int)>();
        var open = new Stack<int>();
        var number = 0;
        for (var start = 0; start < piece.Length; start++)
        {
            if (piece[start] != 0 || At(image, start % width, start / width) == background) continue;
            number++;
            var (left, top, right, bottom) = (width, height, 0, 0);
            Visit(start % width, start / width);
            while (open.TryPop(out var at))
            {
                var (x, y) = (at % width, at / width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                Visit(x - 1, y); Visit(x + 1, y); Visit(x, y - 1); Visit(x, y + 1);
            }
            if (right - left >= tileWidth && bottom - top >= tileHeight && IsSolid(left, top)) result.Add((left, top, right - left, bottom - top));
        }
        return result;

        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || piece[y * width + x] != 0 || At(image, x, y) == background) return;
            piece[y * width + x] = number;
            open.Push(y * width + x);
        }

        bool IsSolid(int left, int top)
        {
            for (var y = top; y < top + tileHeight; y++)
                for (var x = left; x < left + tileWidth; x++) if (piece[y * width + x] != number) return false;
            return true;
        }
    }
}
