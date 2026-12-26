namespace TmxCli;

/// <summary>
/// Draws a tileset enlarged, with each tile's id, its type and collision shape, and its place in a terrain. Only the collision is drawn over the art.
/// Below the tiles is each slope on top of the tile that goes under it.
/// </summary>
static class TilesetPicture
{
    const int MaxSide = 2000, TextScale = 2, Line = (PixelFont.Height + 2) * TextScale, Side = 5, Gap = 2 * Side + 4, Padding = 12, Label = 3 * PixelFont.Advance * TextScale + 8;

    static readonly byte[][] TypeColors = [[255, 0, 0], [255, 255, 255], [255, 220, 0], [0, 220, 255], [160, 90, 30], [255, 120, 0], [255, 0, 200], [120, 200, 0], [0, 60, 255], [130, 130, 130]];
    static ReadOnlySpan<byte> Black => [0, 0, 0, 255];
    static ReadOnlySpan<byte> Empty => [96, 96, 104, 255];
    static ReadOnlySpan<byte> OpenSide => [255, 230, 0, 255];
    static ReadOnlySpan<byte> Plate => [120, 0, 160, 255];

    /// <param name="onlyOutline">Whether to draw only the outlines of the collision.</param>
    /// <returns>What to print.</returns>
    public static string Draw(TsxFile file, CellBox box, string path, bool onlyOutline)
    {
        var art = new TilesetArt(file);
        var sets = WangSet.AllOf(file);
        var terrains = sets.Where(s => file.IdsIn(box).Any(s.Tiles.ContainsKey)).Select(s => s.Terrain).Distinct().ToArray();
        var types = file.Tiles.OrderBy(t => t.Key).Select(t => TypeOf(t.Value)).Distinct().Where(t => t != "").ToArray();
        var drawn = file.IdsIn(box).Where(file.Tiles.ContainsKey).Select(id => TypeOf(file.Tiles[id])).Where(t => t != "").Distinct().OrderBy(t => Array.IndexOf(types, t)).ToArray();
        var hasShapeWithoutType = file.IdsIn(box).Any(id => TypeOf(file.Tiles.GetValueOrDefault(id)) == "" && TileShape.Of(file.Tiles.GetValueOrDefault(id)) != null);

        // Wide enough for "TLRB" and a four-digit id.
        var scale = (int)Math.Ceiling(64.0 / Math.Min(file.TileWidth, file.TileHeight));
        // The id is above a tile. What it is on slopes is below it, where there is any.
        var below = sets.Any(s => file.IdsIn(box).Any(id => LabelOf(s, id) != "")) ? Line : 0;
        var (cellWidth, cellHeight) = (file.TileWidth * scale + Gap, Line + file.TileHeight * scale + below + Gap);
        var pairs = sets.SelectMany(s => s.Under).SelectMany(u => u.Value.Select(slope => (Slope: slope, Tile: u.Key))).Where(p => file.IdsIn(box).Any(id => id == p.Slope || id == Gid.WithoutFlips(p.Tile))).Distinct().OrderBy(p => p.Slope).ThenBy(p => p.Tile).ToArray();
        var pairWidth = Math.Max(file.TileWidth * scale, pairs.Select(p => PixelFont.Width(Gid.TileText(p.Tile)) * TextScale + 8).DefaultIfEmpty().Max()) + Gap;
        var pairHeight = Line * 2 + file.TileHeight * scale * 2 + Gap;
        string[] key = [.. drawn.Select(t => t), .. hasShapeWithoutType ? ["shape without a type"] : Array.Empty<string>(), .. terrains.Select((t, i) => $"{Letter(i)} = {t}: {(sets.First(s => s.Terrain == t) is { HasRoles: false } made ? $"a set of the type {made.Type} made in Tiled, without roles" : "yellow = a side or corner where it ends, S = slope, U36 = goes under slope 36, ? = not a role")}"), .. pairs.Length > 0 ? ["each slope on the tile that goes under it:"] : Array.Empty<string>()];
        var width = Math.Max(Label + box.Width * cellWidth + Padding, key.Select(k => PixelFont.Width(k) * TextScale + 3 * Padding + Line).DefaultIfEmpty().Max());
        var perRow = Math.Max(1, (Math.Max(width, pairs.Length == 0 ? 0 : Math.Min(MaxSide / 2, pairs.Length * pairWidth + 2 * Padding)) - 2 * Padding) / pairWidth);
        width = Math.Max(width, Math.Min(perRow, pairs.Length) * pairWidth + 2 * Padding);
        var pairRows = (pairs.Length + perRow - 1) / perRow;
        var height = Line + Padding + box.Height * cellHeight + key.Length * (Line + 6) + pairRows * pairHeight + Padding;
        if (Math.Max(width, height) > MaxSide)
            throw new CliError($"the picture would be {width}x{height}, too big to read; show at most {Math.Max(1, (MaxSide - Label - Padding) / cellWidth)}x{Math.Max(1, (MaxSide - 200 - pairRows * pairHeight) / cellHeight)} tiles at a time with --box x,y,w,h");

        var sheet = new Sheet(width, height);
        for (var x = box.Left; x < box.Right; x++) sheet.Write($"{x}", Label + (x - box.Left) * cellWidth + cellWidth / 2 - PixelFont.Width($"{x}"), 6, TextScale, Sheet.White, Sheet.Background);
        for (var y = box.Top; y < box.Bottom; y++) sheet.Write($"{y}", 6, Line + Padding + (y - box.Top) * cellHeight + cellHeight / 2 - PixelFont.Height, TextScale, Sheet.White, Sheet.Background);
        foreach (var id in file.IdsIn(box)) DrawTile(id, Label + ((int)id % file.Columns - box.Left) * cellWidth, Line + Padding + ((int)id / file.Columns - box.Top) * cellHeight + Line);

        var top = Line + Padding + box.Height * cellHeight + 8;
        foreach (var line in key)
        {
            if (Array.IndexOf(key, line) < key.Length - terrains.Length - (pairs.Length > 0 ? 1 : 0)) sheet.Fill(Padding, top, Line, Line - 2, [.. ColorOf(Array.IndexOf(types, line)), 255]);
            sheet.Write(line, Padding * 2 + Line, top, TextScale, Sheet.White, Sheet.Background);
            top += Line + 6;
        }
        for (var i = 0; i < pairs.Length; i++)
        {
            var (left, start) = (Padding + i % perRow * pairWidth, top + i / perRow * pairHeight);
            sheet.Write($"{pairs[i].Slope}", left, start, TextScale, Sheet.White, Sheet.Background);
            DrawArt(pairs[i].Slope, left, start + Line);
            DrawArt(pairs[i].Tile, left, start + Line + file.TileHeight * scale);
            sheet.Write(Gid.TileText(pairs[i].Tile), left, start + Line + file.TileHeight * scale * 2 + 4, TextScale, Sheet.White, Sheet.Background);
        }
        Canvas.WritePng(path, sheet.Pixels, width, height);
        return $"{width}x{height}, tiles {box}";

        void DrawArt(uint tile, int left, int top)
        {
            var (w, h) = (file.TileWidth * scale, file.TileHeight * scale);
            sheet.Fill(left, top, w, h, Empty);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    sheet.Blend(left + x, top + y, art.Pixel(Gid.WithoutFlips(tile), (tile & Gid.H) != 0 ? file.TileWidth - 1 - x / scale : x / scale, (tile & Gid.V) != 0 ? file.TileHeight - 1 - y / scale : y / scale));
        }

        void DrawTile(uint id, int left, int top)
        {
            var (w, h) = (file.TileWidth * scale, file.TileHeight * scale);
            DrawArt(id, left, top);
            sheet.Write($"{id}", left, top - Line, TextScale, Sheet.White, Sheet.Background);
            var tile = file.Tiles.GetValueOrDefault(id);
            var type = TypeOf(tile);
            var color = ColorOf(Array.IndexOf(types, type));
            if (tile?.First("objectgroup") is { } group)
                foreach (var shape in ShapesOf(group))
                    for (var y = 0; y < h; y++)
                        for (var x = 0; x < w; x++)
                        {
                            if (!Inside(x, y)) continue;
                            // Black inside the color, to show on art of the same color.
                            if (IsNear(2)) sheet.Blend(left + x, top + y, [.. color, 255]);
                            else if (!onlyOutline) sheet.Blend(left + x, top + y, [.. color, 90]);
                            else if (IsNear(3)) sheet.Blend(left + x, top + y, Black);

                            // Beyond the tile nothing is inside, so that a full tile has an outline too.
                            bool IsNear(int distance) => !(Inside(x - distance, y) && Inside(x + distance, y) && Inside(x, y - distance) && Inside(x, y + distance));

                            bool Inside(int px, int py) => shape.Contains((px + 0.5) / scale, (py + 0.5) / scale);
                        }
            else if (type != "")
                // A type without a shape: a mark beside the id, since what it means is the game's choice.
                sheet.Fill(left + w - PixelFont.Height, top - Line, PixelFont.Height, PixelFont.Height, [.. color, 255]);

            foreach (var set in sets)
            {
                if (!set.Tiles.TryGetValue(id, out var wangId)) continue;
                if (set.HasRoles && !set.IsSlopes && TerrainRole.Of(wangId, 1) is { } role)
                {
                    // Along the outside of the tile.
                    if (!role.Reaches(0)) sheet.Fill(left, top - Side, w, Side, OpenSide);
                    if (!role.Reaches(2)) sheet.Fill(left + w, top, Side, h, OpenSide);
                    if (!role.Reaches(4)) sheet.Fill(left, top + h, w, Side, OpenSide);
                    if (!role.Reaches(6)) sheet.Fill(left - Side, top, Side, h, OpenSide);
                    for (var i = 1; i < 8; i += 2)
                        if ((role.Inner >> i & 1) != 0) sheet.Fill(i is 1 or 3 ? left + w : left - Side, i is 3 or 5 ? top + h : top - Side, Side, Side, OpenSide);
                }
            }
            if (string.Join(" ", sets.Where(s => s.Tiles.ContainsKey(id)).Select(s => LabelOf(s, id))) is { Length: > 0 } label) sheet.Write(label, left, top + h + Side + 2, TextScale, Sheet.White, Plate);
        }

        // The terrain's letter is left out where the picture has only one.
        string LabelOf(WangSet set, uint id)
        {
            if (!set.Tiles.ContainsKey(id)) return "";
            var text = set.Describe(id);
            var isPlain = set.HasRoles && !set.IsSlopes && TerrainRole.Of(set.Tiles[id], 1) != null;
            if (isPlain && terrains.Length == 1) return "";
            return Letter(Array.IndexOf(terrains, set.Terrain)) + (isPlain || !set.HasRoles ? "" : text == "slope" ? "S" : set.IsSlopes && WangSet.IsUnder(set.Tiles[id]) ? "U" + set.UsesOf(id).SelectMany(u => u.Slopes).FirstOrDefault() : "?");
        }

        static IEnumerable<CollisionShape> ShapesOf(XmlElement group) => group.All("object").Select(o => new MapObject(group, o)).Where(o => o.Shape is "rectangle" or "polygon")
            .Select(o => new CollisionShape("", o.Points is { } points ? [.. MapObject.ParsePoints(points["points"]!).Select(p => (o.X + p.X, o.Y + p.Y))]
                : [(o.X, o.Y), (o.X + o.Width, o.Y), (o.X + o.Width, o.Y + o.Height), (o.X, o.Y + o.Height)]));
    }

    static string TypeOf(XmlElement? tile) => tile?["type"] ?? tile?["class"] ?? "";
    static byte[] ColorOf(int type) => type < 0 ? [0, 255, 120] : TypeColors[type % TypeColors.Length];
    static string Letter(int index) => $"{(char)('A' + index % 26)}";
}
