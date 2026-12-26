namespace TmxCli.Commands;

/// <summary>Inserts empty columns or rows, and moves everything beyond them along.</summary>
static class InsertCommand
{
    public static readonly EditCommand Command = new("insert", "columns rows at", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var axis = args.OneOf("columns", "rows");
        var isColumns = axis == "columns";
        var count = WholeNumber(axis, 1, 10000);
        var length = isColumns ? map.Width : map.Height;
        var at = WholeNumber("at", 0, length);

        var (width, height) = isColumns ? (map.Width + count, map.Height) : (map.Width, map.Height + count);
        editor.SetAttribute(map.Element, isColumns ? "width" : "height", $"{length + count}", MapEditor.MapOrder);
        foreach (var layer in map.Layers)
        {
            var gids = new uint[width * height];
            for (var i = 0; i < layer.Gids.Length; i++)
            {
                var (x, y) = (i % map.Width, i / map.Width);
                if (isColumns && x >= at) x += count;
                if (!isColumns && y >= at) y += count;
                gids[y * width + x] = layer.Gids[i];
            }
            editor.SetAttribute(layer.Element, isColumns ? "width" : "height", $"{length + count}", MapEditor.LayerOrder);
            editor.WriteCells(layer, gids, width);
        }

        var size = isColumns ? map.TileWidth : map.TileHeight;
        var (moved, crossing) = (0, new List<int>());
        foreach (var o in map.Objects)
        {
            var (start, end) = isColumns ? (o.Bounds.Left, o.Bounds.Right) : (o.Bounds.Top, o.Bounds.Bottom);
            if (start < at * size) { if (end > at * size) crossing.Add(o.Id); continue; }
            moved++;
            editor.MoveObject(o, isColumns ? count * size : 0, isColumns ? 0 : count * size);
        }

        var output = new List<string> { $"{map.Width}x{map.Height} -> {width}x{height}: {count} empty {axis} at {at}" };
        if (map.Objects.Length > 0) output.Add($"{moved} of {map.Objects.Length} objects moved along");
        if (crossing.Count > 0) output.Add($"objects that cross the place stay where they are: {string.Join(", ", crossing)}");
        return string.Join("\n", output);

        int WholeNumber(string option, int least, int most) => int.TryParse(args.Require(option), out var n) && n >= least && n <= most ? n
            : throw new CliError($"--{option} takes a whole number from {least} to {most}: {args.Get(option)}");
    }
}
