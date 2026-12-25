using System.Globalization;
using StbImageSharp;
using StbImageWriteSharp;

namespace TmxCli;

/// <summary>A picture of a box of the map, one pixel per art pixel.</summary>
class Canvas(TmxMap map, CellBox box)
{
    readonly Dictionary<Tileset, ImageResult> images = [];

    public int Width { get; } = box.Width * map.TileWidth;
    public int Height { get; } = box.Height * map.TileHeight;
    /// <summary>RGBA, not premultiplied.</summary>
    public byte[] Pixels { get; } = new byte[box.Width * map.TileWidth * box.Height * map.TileHeight * 4];

    public static void WritePng(string path, byte[] pixels, int width, int height)
    {
        using var file = File.Create(path);
        new ImageWriter().WritePng(pixels, width, height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
    }

    /// <summary>The pixels with each one repeated to a block of scale x scale.</summary>
    public byte[] Enlarge(int scale)
    {
        if (scale == 1) return Pixels;
        var rowLength = Width * scale * 4;
        var result = new byte[rowLength * Height * scale];
        for (var y = 0; y < Height; y++)
        {
            var row = result.AsSpan(y * scale * rowLength, rowLength);
            for (var x = 0; x < Width * scale; x++) Pixels.AsSpan((y * Width + x / scale) * 4, 4).CopyTo(row[(x * 4)..]);
            for (var i = 1; i < scale; i++) row.CopyTo(result.AsSpan((y * scale + i) * rowLength));
        }
        return result;
    }

    /// <param name="solid">Ignore the layer's opacity.</param>
    public void Draw(Layer layer, bool solid = false)
    {
        var tint = Tint.Of(layer.Element);
        if (Number(layer, "offsetx", 0) != 0 || Number(layer, "offsety", 0) != 0)
            throw new CliError($"layer {Text.Quote(layer.Name)} has a pixel offset; rendering offset layers is not supported");
        var opacity = solid ? 1 : Number(layer, "opacity", 1);
        for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Left; x < box.Right; x++)
                if (layer.Gids[y * map.Width + x] is not 0 and var gid) DrawTile(gid, (x - box.Left) * map.TileWidth, (y - box.Top) * map.TileHeight, opacity, tint);
    }

    /// <summary>The art of one tile, flips applied, drawn in the top left corner.</summary>
    public byte[] ArtOf(uint gid)
    {
        Array.Clear(Pixels);
        DrawTile(gid, 0, 0, 1, Tint.None);
        return [.. Pixels];
    }

    // Digits 0 to 9, 3 wide and 5 high, a row per group of bits from the top.
    static readonly int[] Digits = [0b111_101_101_101_111, 0b010_110_010_010_111, 0b111_001_111_100_111, 0b111_001_111_001_111, 0b101_101_111_001_001,
        0b111_100_111_001_111, 0b111_100_111_101_111, 0b111_001_001_001_001, 0b111_101_111_101_111, 0b111_101_111_001_111];

    /// <summary>Draws a number in a box centered on a map position in pixels.</summary>
    /// <returns>False when the position is outside the picture; nothing is drawn then.</returns>
    public bool DrawMarker(int number, double mapX, double mapY)
    {
        var (x, y) = ((int)Math.Floor(mapX) - box.Left * map.TileWidth, (int)Math.Floor(mapY) - box.Top * map.TileHeight);
        if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
        const int scale = 2, digitWidth = 4 * scale, padding = 3;
        var text = $"{number}";
        var (w, h) = (text.Length * digitWidth - scale + padding * 2, 5 * scale + padding * 2);
        var (left, top) = (x - w / 2, y - h / 2);
        for (var j = 0; j < h; j++)
            for (var i = 0; i < w; i++)
            {
                var edge = i == 0 || j == 0 || i == w - 1 || j == h - 1;
                SetPixel(left + i, top + j, edge || IsInk(i - padding, j - padding) ? White : Magenta);
            }
        return true;

        bool IsInk(int i, int j)
        {
            if (i < 0 || j < 0 || i / digitWidth >= text.Length || j / scale >= 5 || i % digitWidth / scale >= 3) return false;
            return (Digits[text[i / digitWidth] - '0'] >> (14 - (j / scale * 3 + i % digitWidth / scale)) & 1) != 0;
        }
    }

    static ReadOnlySpan<byte> White => [255, 255, 255, 255];
    static ReadOnlySpan<byte> Magenta => [200, 0, 120, 255];

    void SetPixel(int x, int y, ReadOnlySpan<byte> color)
    {
        if (x >= 0 && y >= 0 && x < Width && y < Height) color.CopyTo(Pixels.AsSpan((y * Width + x) * 4));
    }

    static double Number(Layer layer, string attribute, double fallback) =>
        layer.Element[attribute] is { } value ? double.Parse(value, CultureInfo.InvariantCulture) : fallback;

    void DrawTile(uint gid, int left, int top, double opacity, Tint tint)
    {
        var (tileset, id) = map.TileOf(gid);
        var details = tileset.Details;
        var tile = details.FirstFrames.GetValueOrDefault(id, id);
        var image = ImageOf(tileset);
        var (tw, th) = (map.TileWidth, map.TileHeight);
        var (tileX, tileY) = ((int)(tile % details.Columns) * tw, (int)(tile / details.Columns) * th);
        if (tileX + tw > image.Width || tileY + th > image.Height) throw new CliError($"tile {map.TileName(gid)} is outside its image {details.Image}");
        for (var y = 0; y < th; y++)
            for (var x = 0; x < tw; x++)
            {
                var sx = (gid & Gid.H) != 0 ? tw - 1 - x : x;
                var sy = (gid & Gid.V) != 0 ? th - 1 - y : y;
                if ((gid & Gid.D) != 0) (sx, sy) = (sy, sx);
                Blend(image.Data, ((tileY + sy) * image.Width + tileX + sx) * 4, ((top + y) * Width + left + x) * 4, opacity, tint);
            }
    }

    void Blend(byte[] source, int s, int d, double opacity, Tint tint) =>
        Over(Pixels, d, [source[s] * tint.R / 255.0, source[s + 1] * tint.G / 255.0, source[s + 2] * tint.B / 255.0], source[s + 3] / 255.0 * opacity * tint.A / 255.0);

    /// <summary>Draws a color over the RGBA pixel at an index.</summary>
    public static void Over(byte[] pixels, int at, ReadOnlySpan<double> color, double alpha)
    {
        if (alpha == 0) return;
        var underAlpha = pixels[at + 3] / 255.0 * (1 - alpha);
        var total = alpha + underAlpha;
        for (var c = 0; c < 3; c++) pixels[at + c] = Round((color[c] * alpha + pixels[at + c] * underAlpha) / total);
        pixels[at + 3] = Round(total * 255);
    }

    static byte Round(double value) => (byte)Math.Floor(value + 0.5);

    ImageResult ImageOf(Tileset tileset)
    {
        if (images.TryGetValue(tileset, out var image)) return image;
        var path = tileset.Details.Image;
        if (!File.Exists(path)) throw new CliError($"tileset image not found: {path}");
        return images[tileset] = ImageResult.FromMemory(File.ReadAllBytes(path), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
    }
}
