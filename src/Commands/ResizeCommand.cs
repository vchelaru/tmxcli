namespace TmxCli.Commands;

static class ResizeCommand
{
    static readonly string[] Anchors = ["top-left", "top", "top-right", "left", "center", "right", "bottom-left", "bottom", "bottom-right"];

    public static string Run(string[] argv)
    {
        var args = new Arguments("resize", argv, 2, "size anchor offset", "crop");
        var map = new TmxMap(args.Positional[0]);
        var (width, height) = CellBox.ParsePair(args.Require("size"));
        if (width < 1 || height < 1) throw new CliError("--size needs a width and height of at least 1");
        if (args.Has("anchor") && args.Has("offset")) throw new CliError("give --anchor or --offset, not both");
        var (offsetX, offsetY) = args.Get("offset") is { } offset ? CellBox.ParsePair(offset) : AnchorOffset(args.Get("anchor") ?? "top-left", width - map.Width, height - map.Height);

        // The part of the old map that stays.
        var kept = new CellBox(Math.Max(0, -offsetX), Math.Max(0, -offsetY), Math.Min(map.Width, width - offsetX), Math.Min(map.Height, height - offsetY));
        var cutCells = map.Layers.Select(layer => (layer.Name, Cells: Enumerable.Range(0, layer.Gids.Length).Where(i => layer.Gids[i] != 0 && !Keeps(i % map.Width, i / map.Width)).ToList()))
            .Where(l => l.Cells.Count > 0).ToArray();
        var cutObjects = map.Objects.Where(o => IsInside(o, map.Whole) && !IsInside(o, kept)).ToArray();
        if (!args.Has("crop") && cutCells.Length + cutObjects.Length > 0)
            throw new CliError($"resizing to {width}x{height} would cut these off; pass --crop to lose them:\n" + string.Join("\n",
                cutCells.Select(l => $"  {Text.Quote(l.Name)} {l.Cells.Count} cells, bounds {CellList.Bounds(map.Width, l.Cells)}")
                .Concat(cutObjects.Select(o => $"  {Text.Quote(o.Group["name"] ?? "")} object {o.Describe()}"))));

        var editor = new MapEditor(map);
        if ((width, height, offsetX, offsetY) != (map.Width, map.Height, 0, 0))
        {
            SetSize(map.Element, MapEditor.MapOrder);
            foreach (var layer in map.Layers)
            {
                SetSize(layer.Element, MapEditor.LayerOrder);
                var gids = new uint[width * height];
                for (var y = kept.Top; y < kept.Bottom; y++)
                    for (var x = kept.Left; x < kept.Right; x++)
                        gids[(y + offsetY) * width + x + offsetX] = layer.Gids[y * map.Width + x];
                editor.WriteCells(layer, gids);
            }
            foreach (var group in cutObjects.GroupBy(o => o.Group)) editor.RemoveChildren(group.Key, [.. group.Select(o => o.Element)]);
            foreach (var o in map.Objects.Except(cutObjects))
            {
                if (offsetX != 0) editor.SetAttribute(o.Element, "x", Moved(o.X, offsetX * map.TileWidth), MapEditor.ObjectOrder);
                if (offsetY != 0) editor.SetAttribute(o.Element, "y", Moved(o.Y, offsetY * map.TileHeight), MapEditor.ObjectOrder);
            }
        }
        editor.Save(args.Positional[1]);
        var cut = cutCells.Length + cutObjects.Length == 0 ? "" : $", cut off {cutCells.Sum(l => l.Cells.Count)} cells and {cutObjects.Length} objects";
        return $"{map.Width}x{map.Height} -> {width}x{height}, content moved by {offsetX},{offsetY}{cut}";

        bool Keeps(int x, int y) => x >= kept.Left && x < kept.Right && y >= kept.Top && y < kept.Bottom;

        // Touching the edge from outside doesn't count, but a point or line on the edge does.
        bool IsInside(MapObject o, CellBox box)
        {
            var (left, top, right, bottom) = o.Bounds;
            return Overlaps(left, right, box.Left * map.TileWidth, box.Right * map.TileWidth) && Overlaps(top, bottom, box.Top * map.TileHeight, box.Bottom * map.TileHeight);
        }

        static bool Overlaps(double from, double to, double start, double end) => start < end && (from == to ? from >= start && from <= end : from < end && to > start);

        // Rounded so that adding doesn't turn 228.667 into 260.66700000000003.
        static string Moved(double from, int by) => Num.Format(Math.Round(from + by, 9));

        void SetSize(XmlElement element, string order)
        {
            editor.SetOrRemoveAttribute(element, "width", $"{width}", order);
            editor.SetOrRemoveAttribute(element, "height", $"{height}", order);
        }
    }

    /// <summary>How far the content moves so that the anchored corner, side or center stays where it is on the map.</summary>
    static (int X, int Y) AnchorOffset(string anchor, int addedColumns, int addedRows)
    {
        if (!Anchors.Contains(anchor)) throw new CliError($"--anchor takes one of {string.Join(", ", Anchors)}: {anchor}");
        return (anchor.Contains("left") ? 0 : anchor.Contains("right") ? addedColumns : addedColumns / 2,
            anchor.Contains("top") ? 0 : anchor.Contains("bottom") ? addedRows : addedRows / 2);
    }
}
