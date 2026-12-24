namespace TmxCli.Commands;

static class CopyCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("copy", argv, 2, "layer box to to-layer from mirror");
        var map = new TmxMap(args.Positional[0]);
        var source = args.Get("from") is { } from ? new TmxMap(from) : map;
        var sourceLayer = source.FindLayer(args.Require("layer"));
        var box = CellBox.Parse(source, args.Require("box"));
        var layer = map.FindLayer(args.Get("to-layer") ?? sourceLayer.Name);
        var (toX, toY) = CellBox.ParsePair(args.Require("to"));
        var (mirrorX, mirrorY) = args.Get("mirror") switch
        {
            null => (false, false),
            "h" => (true, false),
            "v" => (false, true),
            var other => throw new CliError($"--mirror must be h or v, got {Text.Quote(other)}"),
        };
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(map);

        var gids = layer.Gids.ToArray();
        for (var y = 0; y < box.Height; y++)
            for (var x = 0; x < box.Width; x++)
            {
                var fromX = mirrorX ? box.Width - 1 - x : x;
                var fromY = mirrorY ? box.Height - 1 - y : y;
                gids[(toY + y) * map.Width + toX + x] = Mirror(Convert(sourceLayer.Gids[(box.Top + fromY) * source.Width + box.Left + fromX]));
            }
        var editor = new MapEditor(map);
        var changed = editor.SetCells(layer, gids);
        editor.Save(args.Positional[1]);
        return $"{Text.Quote(layer.Name)}: {changed} cells changed";

        // Tiled applies the diagonal flip before the other two, so toggling H or V mirrors a tile that is already flipped or rotated.
        uint Mirror(uint gid) => gid == 0 ? 0 : gid ^ (mirrorX ? Gid.H : 0) ^ (mirrorY ? Gid.V : 0);

        // The same tile in the target map's numbering.
        uint Convert(uint gid)
        {
            if (gid == 0 || source == map) return gid;
            var (tileset, id) = source.TileOf(gid);
            var key = tileset.Key;
            var mine = map.Tilesets.FirstOrDefault(t => t.Key == key)
                ?? throw new CliError($"{map.File} doesn't use tileset {Text.Quote(tileset.Name)} ({key}), which the box needs; add it in Tiled first");
            return mine.FirstGid + id | Gid.FlipsOf(gid);
        }
    }
}
