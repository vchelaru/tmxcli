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
        if (Number(layer.Element, "offsetx", 0) != 0 || Number(layer.Element, "offsety", 0) != 0)
            throw new CliError($"layer {Text.Quote(layer.Name)} has a pixel offset; rendering offset layers is not supported");
        var opacity = solid ? 1 : Number(layer.Element, "opacity", 1);
        for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Left; x < box.Right; x++)
                if (layer.Gids[y * map.Width + x] is not 0 and var gid) DrawTile(gid, (x - box.Left) * map.TileWidth, (y - box.Top) * map.TileHeight, opacity, tint);
    }

    /// <summary>Draws a tile object at its size and rotation, which turns it around its bottom left corner.</summary>
    public void Draw(MapObject o)
    {
        var (width, height) = (o.Width, o.Height);
        if (width <= 0 || height <= 0) return;
        var art = new TileArt(map, this, uint.Parse(o.Element["gid"]!));
        var (tint, opacity) = (Tint.Of(o.Group), Number(o.Group, "opacity", 1));
        var (left, bottom) = (o.X + Number(o.Group, "offsetx", 0) - box.Left * map.TileWidth, o.Y + Number(o.Group, "offsety", 0) - box.Top * map.TileHeight);
        var (sin, cos) = Math.SinCos(Number(o.Element, "rotation", 0) * Math.PI / 180);
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                // The middle of the pixel, turned back.
                var (dx, dy) = (x + 0.5 - left, y + 0.5 - bottom);
                var (u, v) = ((dx * cos + dy * sin) / width, (dy * cos - dx * sin) / height + 1);
                if (u >= 0 && v >= 0 && u < 1 && v < 1)
                    Blend(art.Pixels, art.IndexOf((int)(u * map.TileWidth), (int)(v * map.TileHeight)), (y * Width + x) * 4, opacity, tint);
            }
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

    static double Number(XmlElement element, string attribute, double fallback) =>
        element[attribute] is { } value ? double.Parse(value, CultureInfo.InvariantCulture) : fallback;

    void DrawTile(uint gid, int left, int top, double opacity, Tint tint)
    {
        var art = new TileArt(map, this, gid);
        for (var y = 0; y < map.TileHeight; y++)
            for (var x = 0; x < map.TileWidth; x++) Blend(art.Pixels, art.IndexOf(x, y), ((top + y) * Width + left + x) * 4, opacity, tint);
    }

    /// <summary>Where a tile's pixels are in its tileset's image: its first frame's if it is animated, with its flips.</summary>
    class TileArt
    {
        readonly uint gid;
        readonly int width, height, left, top, imageWidth;

        public byte[] Pixels { get; }

        public TileArt(TmxMap map, Canvas canvas, uint gid)
        {
            this.gid = gid;
            (width, height) = (map.TileWidth, map.TileHeight);
            var (tileset, id) = map.TileOf(gid);
            var details = tileset.Details;
            var tile = details.FirstFrames.GetValueOrDefault(id, id);
            var image = canvas.ImageOf(tileset);
            (left, top) = (details.Margin + (int)(tile % details.Columns) * (width + details.Spacing), details.Margin + (int)(tile / details.Columns) * (height + details.Spacing));
            if (left + width > image.Width || top + height > image.Height) throw new CliError($"tile {map.TileName(gid)} is outside its image {details.Image}");
            (Pixels, imageWidth) = (image.Data, image.Width);
        }

        public int IndexOf(int x, int y)
        {
            if ((gid & Gid.H) != 0) x = width - 1 - x;
            if ((gid & Gid.V) != 0) y = height - 1 - y;
            if ((gid & Gid.D) != 0) (x, y) = (y, x);
            return ((top + y) * imageWidth + left + x) * 4;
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
