namespace TmxCli.Commands;

/// <summary>Moves a box of cells as Tiled does with a selection that is cut and pasted: the box is emptied, and only its filled cells are put down.</summary>
static class MoveCommand
{
    public static readonly EditCommand Command = new("move", "layer box to", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var layers = args.GetAll("layer")?.Distinct().Select(map.FindLayer).ToArray() ?? throw new CliError($"--layer is required: a layer to move the box on. Repeat for more. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}");
        var box = CellBox.Parse(map, args.Require("box"));
        var (toX, toY) = CellBox.ParsePair(args.Require("to"));
        new CellBox(toX, toY, toX + box.Width, toY + box.Height).InsideOf(map);

        var cells = new List<KeyValuePair<string, uint[]>>();
        var notes = new List<string>();
        foreach (var layer in layers)
        {
            var gids = layer.Gids.ToArray();
            foreach (var (x, y) in box.Cells) gids[y * map.Width + x] = 0;
            var replaced = new List<uint>();
            foreach (var (x, y) in box.Cells)
            {
                var gid = layer.Gids[y * map.Width + x];
                if (gid == 0) continue;
                var target = (y - box.Top + toY) * map.Width + x - box.Left + toX;
                if (gids[target] != 0 && gids[target] != gid) replaced.Add(gids[target]);
                gids[target] = gid;
            }
            if (replaced.Count > 0) notes.Add($"{Text.Quote(layer.Name)}: {CellList.Replaced(map, [.. replaced])}");
            cells.Add(new(layer.Name, gids));
        }
        var objects = map.Objects.Where(o => o.IsIn(map, box)).Select(o => o.Id).ToArray();
        if (objects.Length > 0) notes.Add($"objects in the box were not moved: {string.Join(", ", objects)}; \"object --set\" moves one");
        return string.Join("\n", notes.Prepend(editor.SetCells(cells)));
    }
}
