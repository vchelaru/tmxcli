using System.Globalization;
using StbImageSharp;
using StbImageWriteSharp;

namespace TmxCli.Commands;

static class RenderCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("render", argv, 2, "box layer glue scale", "hidden");
        var map = new TmxMap(args.Positional[0]);
        var path = args.Positional[1];
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .png path: {path}");
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var scale = args.Get("scale") is not { } s ? 1 : int.TryParse(s, out var n) && n is >= 1 and <= 8 ? n : throw new CliError($"--scale takes a whole number from 1 to 8: {s}");
        var hidden = args.Has("hidden");
        if (args.Has("layer") && hidden) throw new CliError("--layer already draws hidden layers; drop --hidden");
        var chosen = args.GetAll("layer")?.Select(map.FindLayer).ToArray();

        var items = args.Get("glue") is { } screen ? GlueItem.Read(screen) : null;

        var canvas = new Canvas(map, box);
        foreach (var layer in map.Layers.Where(l => chosen?.Contains(l) ?? (l.Visible || hidden))) canvas.Draw(layer);
        var legend = items?.Select((item, i) => Mark(map, canvas, item, i + 1)).ToArray();
        using (var file = File.Create(path))
            new ImageWriter().WritePng(canvas.Enlarge(scale), canvas.Width * scale, canvas.Height * scale, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
        var size = $"{canvas.Width * scale}x{canvas.Height * scale}";
        return legend == null ? size : string.Join("\n", [size, legend.Length == 0 ? "no placed items" : "items (number name type cell)", .. legend]);
    }

    /// <summary>Draws an item's number at its position and returns its legend line.</summary>
    static string Mark(TmxMap map, Canvas canvas, GlueItem item, int number)
    {
        var (x, y) = ((int)Math.Floor(item.X / map.TileWidth), (int)Math.Floor(item.Y / map.TileHeight));
        var line = $"  {number} {Text.Quote(item.Name)} {item.Type[(item.Type.LastIndexOf('\\') + 1)..]} {x},{y}";
        if (!canvas.DrawMarker(number, item.X, item.Y)) line += " outside the picture";
        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return line;
        var solid = map.Layers.Where(l => l.Name.Equals("GameplayLayer", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Gids[y * map.Width + x]).Where(gid => gid != 0).Select(map.TypeOf)
            .FirstOrDefault(type => type?.EndsWith("SolidCollision", StringComparison.Ordinal) == true);
        return solid == null ? line : $"{line} ON {solid}";
    }

    class Canvas(TmxMap map, CellBox box)
    {
        readonly Dictionary<Tileset, ImageResult> images = [];

        public int Width { get; } = box.Width * map.TileWidth;
        public int Height { get; } = box.Height * map.TileHeight;
        /// <summary>RGBA, not premultiplied.</summary>
        public byte[] Pixels { get; } = new byte[box.Width * map.TileWidth * box.Height * map.TileHeight * 4];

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

        public void Draw(Layer layer)
        {
            var tint = Tint.Of(layer.Element);
            if (Number(layer, "offsetx", 0) != 0 || Number(layer, "offsety", 0) != 0)
                throw new CliError($"layer {Text.Quote(layer.Name)} has a pixel offset; rendering offset layers is not supported");
            var opacity = Number(layer, "opacity", 1);
            for (var y = box.Top; y < box.Bottom; y++)
                for (var x = box.Left; x < box.Right; x++)
                    if (layer.Gids[y * map.Width + x] is not 0 and var gid) DrawTile(gid, (x - box.Left) * map.TileWidth, (y - box.Top) * map.TileHeight, opacity, tint);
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

        void Blend(byte[] source, int s, int d, double opacity, Tint tint)
        {
            var sourceAlpha = source[s + 3] / 255.0 * opacity * tint.A / 255.0;
            if (sourceAlpha == 0) return;
            var underAlpha = Pixels[d + 3] / 255.0 * (1 - sourceAlpha);
            var alpha = sourceAlpha + underAlpha;
            for (var c = 0; c < 3; c++)
                Pixels[d + c] = Round((source[s + c] * (c == 0 ? tint.R : c == 1 ? tint.G : tint.B) / 255.0 * sourceAlpha + Pixels[d + c] * underAlpha) / alpha);
            Pixels[d + 3] = Round(alpha * 255);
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
}
