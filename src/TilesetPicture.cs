namespace TmxCli;

/// <summary>Draws a tileset enlarged, with each tile's id, its type and collision shape, and its place in a terrain.</summary>
static class TilesetPicture
{
    const int MaxSide = 2000, TextScale = 2, Line = (PixelFont.Height + 2) * TextScale, Gap = 6, Padding = 12, Label = 3 * PixelFont.Advance * TextScale + 8;

    static readonly byte[][] TypeColors = [[255, 0, 0], [255, 255, 255], [255, 220, 0], [0, 220, 255], [160, 90, 30], [255, 120, 0], [255, 0, 200], [120, 200, 0], [0, 60, 255], [130, 130, 130]];
    static ReadOnlySpan<byte> Black => [0, 0, 0, 255];
    static ReadOnlySpan<byte> Empty => [96, 96, 104, 255];
    static ReadOnlySpan<byte> OpenSide => [255, 230, 0, 255];
    static ReadOnlySpan<byte> Plate => [120, 0, 160, 255];

    /// <returns>What to print.</returns>
    public static string Draw(TsxFile file, CellBox box, string path)
    {
        var art = new TilesetArt(file);
        var sets = WangSet.AllOf(file);
        var terrains = sets.Where(s => file.IdsIn(box).Any(s.Tiles.ContainsKey)).Select(s => s.Terrain).Distinct().ToArray();
        var types = file.Tiles.OrderBy(t => t.Key).Select(t => TypeOf(t.Value)).Distinct().Where(t => t != "").ToArray();
        var drawn = file.IdsIn(box).Where(file.Tiles.ContainsKey).Select(id => TypeOf(file.Tiles[id])).Where(t => t != "").Distinct().OrderBy(t => Array.IndexOf(types, t)).ToArray();
        var hasShapeWithoutType = file.IdsIn(box).Any(id => TypeOf(file.Tiles.GetValueOrDefault(id)) == "" && TileShape.Of(file.Tiles.GetValueOrDefault(id)) != null);

        // Wide enough for "TLRB" and a four-digit id.
        var scale = (int)Math.Ceiling(64.0 / Math.Min(file.TileWidth, file.TileHeight));
        var (cellWidth, cellHeight) = (file.TileWidth * scale + Gap, file.TileHeight * scale + Gap);
        string[] key = [.. drawn.Select(t => t), .. hasShapeWithoutType ? ["shape without a type"] : Array.Empty<string>(), .. terrains.Select((t, i) => $"{Letter(i)} = {t}: yellow = a side or corner where it ends, S = slope, U36 = goes under slope 36, ? = not a role")];
        var width = Math.Max(Label + box.Width * cellWidth + Padding, key.Select(k => PixelFont.Width(k) * TextScale + 3 * Padding + Line).DefaultIfEmpty().Max());
        var height = Line + Padding + box.Height * cellHeight + key.Length * (Line + 6) + Padding;
        if (Math.Max(width, height) > MaxSide)
            throw new CliError($"the picture would be {width}x{height}, too big to read; show at most {Math.Max(1, (MaxSide - Label - Padding) / cellWidth)}x{Math.Max(1, (MaxSide - 200) / cellHeight)} tiles at a time with --box x,y,w,h");

        var sheet = new Sheet(width, height);
        for (var x = box.Left; x < box.Right; x++) sheet.Write($"{x}", Label + (x - box.Left) * cellWidth + cellWidth / 2 - PixelFont.Width($"{x}"), 6, TextScale, Sheet.White, Sheet.Background);
        for (var y = box.Top; y < box.Bottom; y++) sheet.Write($"{y}", 6, Line + Padding + (y - box.Top) * cellHeight + cellHeight / 2 - PixelFont.Height, TextScale, Sheet.White, Sheet.Background);
        foreach (var id in file.IdsIn(box)) DrawTile(id, Label + ((int)id % file.Columns - box.Left) * cellWidth, Line + Padding + ((int)id / file.Columns - box.Top) * cellHeight);

        var top = Line + Padding + box.Height * cellHeight + 8;
        foreach (var line in key)
        {
            if (Array.IndexOf(key, line) < key.Length - terrains.Length) sheet.Fill(Padding, top, Line, Line - 2, [.. ColorOf(Array.IndexOf(types, line)), 255]);
            sheet.Write(line, Padding * 2 + Line, top, TextScale, Sheet.White, Sheet.Background);
            top += Line + 6;
        }
        Canvas.WritePng(path, sheet.Pixels, width, height);
        return $"{width}x{height}, tiles {box}";

        void DrawTile(uint id, int left, int top)
        {
            var (w, h) = (file.TileWidth * scale, file.TileHeight * scale);
            sheet.Fill(left, top, w, h, Empty);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++) sheet.Blend(left + x, top + y, art.Pixel(id, x / scale, y / scale));
            var tile = file.Tiles.GetValueOrDefault(id);
            var type = TypeOf(tile);
            var color = ColorOf(Array.IndexOf(types, type));
            if (tile?.First("objectgroup") is { } group)
                foreach (var shape in ShapesOf(group))
                    for (var y = 0; y < h; y++)
                        for (var x = 0; x < w; x++)
                        {
                            if (!Inside(x, y)) continue;
                            var isEdge = !(Inside(x - 2, y) && Inside(x + 2, y) && Inside(x, y - 2) && Inside(x, y + 2));
                            sheet.Blend(left + x, top + y, [.. color, (byte)(isEdge ? 255 : 90)]);

                            bool Inside(int px, int py) => shape.Contains((px + 0.5) / scale, (py + 0.5) / scale);
                        }
            else if (type != "")
                // A type without a shape: a band, since what it means is the game's choice.
                sheet.Fill(left, top + h - 5, w, 5, [.. color, 255]);

            foreach (var set in sets)
            {
                if (!set.Tiles.TryGetValue(id, out var wangId)) continue;
                var text = set.Describe(id);
                var letter = Letter(Array.IndexOf(terrains, set.Terrain));
                if (set.HasRoles && !set.IsSlopes && TerrainRole.Of(wangId, 1) is { } role)
                {
                    const int thick = 5;
                    if (!role.Reaches(0)) sheet.Fill(left, top, w, thick, OpenSide);
                    if (!role.Reaches(2)) sheet.Fill(left + w - thick, top, thick, h, OpenSide);
                    if (!role.Reaches(4)) sheet.Fill(left, top + h - thick, w, thick, OpenSide);
                    if (!role.Reaches(6)) sheet.Fill(left, top, thick, h, OpenSide);
                    for (var i = 1; i < 8; i += 2)
                        if ((role.Inner >> i & 1) != 0) sheet.Fill(i is 1 or 3 ? left + w - 14 : left, i is 3 or 5 ? top + h - 14 : top, 14, 14, OpenSide);
                    text = "";
                }
                else text = text == "slope" ? "S" : text.StartsWith("under ", StringComparison.Ordinal) ? "U" + text[6..].Split(',')[0] : "?";
                sheet.Write(letter + text, left + 9, top + h - 9 - PixelFont.Height * TextScale, TextScale, Sheet.White, Plate);
            }
            sheet.Write($"{id}", left + 9, top + 9, TextScale, Sheet.White, Black);
        }

        static IEnumerable<CollisionShape> ShapesOf(XmlElement group) => group.All("object").Select(o => new MapObject(group, o)).Where(o => o.Shape is "rectangle" or "polygon")
            .Select(o => new CollisionShape("", o.Points is { } points ? [.. MapObject.ParsePoints(points["points"]!).Select(p => (o.X + p.X, o.Y + p.Y))]
                : [(o.X, o.Y), (o.X + o.Width, o.Y), (o.X + o.Width, o.Y + o.Height), (o.X, o.Y + o.Height)]));
    }

    static string TypeOf(XmlElement? tile) => tile?["type"] ?? tile?["class"] ?? "";
    static byte[] ColorOf(int type) => type < 0 ? [0, 255, 120] : TypeColors[type % TypeColors.Length];
    static string Letter(int index) => $"{(char)('A' + index % 26)}";
}
