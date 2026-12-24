using System.Globalization;
using StbImageSharp;
using StbImageWriteSharp;

namespace TmxCli.Commands;

static class RenderCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("render", argv, 2, "box layer", "hidden");
        var map = new TmxMap(args.Positional[0]);
        var path = args.Positional[1];
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .png path: {path}");
        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var hidden = args.Has("hidden");
        if (args.Has("layer") && hidden) throw new CliError("--layer already draws hidden layers; drop --hidden");
        var chosen = args.GetAll("layer")?.Select(map.FindLayer).ToArray();

        var canvas = new Canvas(map, box);
        foreach (var layer in map.Layers.Where(l => chosen?.Contains(l) ?? (l.Visible || hidden))) canvas.Draw(layer);
        using (var file = File.Create(path))
            new ImageWriter().WritePng(canvas.Pixels, canvas.Width, canvas.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
        return $"{canvas.Width}x{canvas.Height}";
    }

    class Canvas(TmxMap map, CellBox box)
    {
        readonly Dictionary<Tileset, ImageResult> images = [];

        public int Width { get; } = box.Width * map.TileWidth;
        public int Height { get; } = box.Height * map.TileHeight;
        /// <summary>RGBA, not premultiplied.</summary>
        public byte[] Pixels { get; } = new byte[box.Width * map.TileWidth * box.Height * map.TileHeight * 4];

        public void Draw(Layer layer)
        {
            var tint = layer.Element["tintcolor"];
            if (!string.IsNullOrEmpty(tint) && tint.ToLowerInvariant() is not ("#ffffff" or "#ffffffff"))
                throw new CliError($"layer {Text.Quote(layer.Name)} has tint {tint}; rendering tinted layers is not supported");
            if (Number(layer, "offsetx", 0) != 0 || Number(layer, "offsety", 0) != 0)
                throw new CliError($"layer {Text.Quote(layer.Name)} has a pixel offset; rendering offset layers is not supported");
            var opacity = Number(layer, "opacity", 1);
            for (var y = box.Top; y < box.Bottom; y++)
                for (var x = box.Left; x < box.Right; x++)
                    if (layer.Gids[y * map.Width + x] is not 0 and var gid) DrawTile(gid, (x - box.Left) * map.TileWidth, (y - box.Top) * map.TileHeight, opacity);
        }

        static double Number(Layer layer, string attribute, double fallback) =>
            layer.Element[attribute] is { } value ? double.Parse(value, CultureInfo.InvariantCulture) : fallback;

        void DrawTile(uint gid, int left, int top, double opacity)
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
                    Blend(image.Data, ((tileY + sy) * image.Width + tileX + sx) * 4, ((top + y) * Width + left + x) * 4, opacity);
                }
        }

        void Blend(byte[] source, int s, int d, double opacity)
        {
            var sourceAlpha = source[s + 3] / 255.0 * opacity;
            if (sourceAlpha == 0) return;
            var underAlpha = Pixels[d + 3] / 255.0 * (1 - sourceAlpha);
            var alpha = sourceAlpha + underAlpha;
            for (var c = 0; c < 3; c++) Pixels[d + c] = Round((source[s + c] * sourceAlpha + Pixels[d + c] * underAlpha) / alpha);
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
