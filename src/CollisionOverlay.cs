namespace TmxCli;

/// <summary>Draws collision shapes over a picture of a box of the map, translucent and outlined, or only outlined, with a color per type.</summary>
class CollisionOverlay(TmxMap map, CellBox box, int scale, CollisionRule rule, IReadOnlyCollection<string> extraTypes, bool onlyOutline)
{
    // By a type's place in the tilesets, so a type looks the same in every picture of the game's maps.
    static readonly byte[][] Colors =
    [
        [255, 0, 0], [255, 255, 255], [255, 220, 0], [160, 90, 30], [0, 220, 255], [90, 0, 200], [255, 120, 0], [255, 0, 200], [120, 200, 0], [0, 60, 255], [0, 160, 110], [130, 130, 130],
    ];

    readonly Collision collision = new(map, rule.Engine, extraTypes);
    readonly List<string> types = [.. new Collision(map, rule.Engine, extraTypes).Types];
    /// <summary>The types drawn so far, for the key.</summary>
    readonly SortedSet<int> used = [];

    public void Draw(byte[] pixels, IEnumerable<CollisionLayer> layers)
    {
        var (width, height) = (box.Width * map.TileWidth * scale, box.Height * map.TileHeight * scale);
        var masks = new SortedDictionary<int, bool[]>();
        var cells = collision.Of(layers);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                // The middle of the pixel, in map pixels.
                var (mapX, mapY) = ((x + 0.5) / scale, (y + 0.5) / scale);
                var (cellX, cellY) = ((int)mapX / map.TileWidth, (int)mapY / map.TileHeight);
                foreach (var shape in cells[(box.Top + cellY) * map.Width + box.Left + cellX])
                {
                    if (!shape.Contains(mapX - cellX * map.TileWidth, mapY - cellY * map.TileHeight)) continue;
                    var type = types.IndexOf(shape.Type);
                    if (type < 0) { type = types.Count; types.Add(shape.Type); }
                    if (!masks.TryGetValue(type, out var mask)) masks[type] = mask = new bool[width * height];
                    mask[y * width + x] = true;
                }
            }
        foreach (var (type, mask) in masks)
        {
            used.Add(type);
            double[] color = [.. ColorOf(type).Select(c => (double)c)];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    if (!mask[y * width + x]) continue;
                    if (!onlyOutline) Canvas.Over(pixels, (y * width + x) * 4, color, IsEdge(x, y) ? 1 : 0.45);
                    // Black inside the color, to show on art of the same color.
                    else if (IsNear(x, y, 3)) Canvas.Over(pixels, (y * width + x) * 4, color, 1);
                    else if (IsNear(x, y, 4)) Canvas.Over(pixels, (y * width + x) * 4, [0, 0, 0], 1);
                }

            bool IsEdge(int x, int y) => !(In(x - 1, y) && In(x + 1, y) && In(x, y - 1) && In(x, y + 1));

            // Whether something that isn't of this type is less than so many pixels away.
            bool IsNear(int x, int y, int distance) => !Enumerable.Range(1, distance - 1).All(d => In(x - d, y) && In(x + d, y) && In(x, y - d) && In(x, y + d));

            bool In(int x, int y) => x < 0 || y < 0 || x >= width || y >= height || mask[y * width + x];
        }
    }

    static byte[] ColorOf(int type) => Colors[type % Colors.Length];

    /// <summary>Adds a row below the picture with each type's color, so the cells above stay where they are.</summary>
    public (byte[] Pixels, int Width, int Height) AddKey(byte[] pixels, int width, int height)
    {
        const int textScale = 2, swatch = PixelFont.Height * textScale, padding = 10, row = swatch + padding * 2;
        if (used.Count == 0) return (pixels, width, height);
        var sheet = new Sheet(Math.Max(width, padding + used.Max(t => EntryWidth(types[t]))), height + row * used.Count);
        for (var y = 0; y < height; y++) pixels.AsSpan(y * width * 4, width * 4).CopyTo(sheet.Pixels.AsSpan(y * sheet.Width * 4));
        var top = height + padding;
        foreach (var type in used)
        {
            sheet.Fill(padding, top, swatch, swatch, [.. ColorOf(type), 255]);
            sheet.Write(types[type], padding + swatch + padding, top, textScale, Sheet.White, Sheet.Background);
            top += row;
        }
        return (sheet.Pixels, sheet.Width, sheet.Height);

        static int EntryWidth(string name) => swatch + padding + PixelFont.Width(name) * textScale + padding;
    }

    /// <summary>What to print: the rule and each type's color.</summary>
    public string Describe() => string.Join("\n", [$"{rule}", .. collision.ObjectWarning(), .. collision.LeftOut(map.Layers), used.Count == 0 ? "no collision" : "collision: " + string.Join(", ", used.Select(t => $"{types[t]} #{Convert.ToHexStringLower(ColorOf(t))}"))]);
}
