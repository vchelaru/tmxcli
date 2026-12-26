namespace TmxCli.Commands;

static class SetCommand
{
    public static readonly EditCommand Command = new("set", "layer at box tile type flip", "clear", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var layer = map.FindLayer(args.Require("layer"));
        var box = args.OneOf("at", "box") == "at" ? CellBox.ParseCell(map, args.Get("at")!) : CellBox.Parse(map, args.Get("box")!);
        var what = args.OneOf("tile", "type", "clear");
        var flip = args.Get("flip")?.ToUpperInvariant() ?? "";
        if (flip.Any(c => c is not ('H' or 'V' or 'D'))) throw new CliError($"--flip takes the letters H, V and D: {flip}");
        if (flip != "" && what == "clear") throw new CliError("--flip can't be combined with --clear");

        var note = "";
        var gid = what switch
        {
            "tile" => map.ParseTile(args.Get("tile")!),
            "type" => OnlyTileOfType(map, args.Get("type")!, out note),
            _ => 0u,
        };
        if (flip.Contains('H')) gid |= Gid.H;
        if (flip.Contains('V')) gid |= Gid.V;
        if (flip.Contains('D')) gid |= Gid.D;

        var gids = layer.Gids.ToArray();
        for (var y = box.Top; y < box.Bottom; y++) gids.AsSpan(y * map.Width + box.Left, box.Width).Fill(gid);
        var changed = editor.SetCells(layer, gids);
        return $"{Text.Quote(layer.Name)}: {changed} cells changed{note}";
    }

    static uint OnlyTileOfType(TmxMap map, string type, out string note)
    {
        note = "";
        var hits = map.GidsOfType(type);
        if (hits.Length == 1) return hits[0];
        int Used(uint gid) => map.Layers.Sum(l => l.Gids.Count(g => Gid.WithoutFlips(g) == gid));
        if (hits.Where(g => Used(g) > 0).ToArray() is [var only])
        {
            note = $"\nwith {map.TileName(only)}, the only one of the {hits.Length} tiles with type {Text.Quote(type)} that this map uses ({Used(only)} times before)";
            return only;
        }
        throw new CliError($"{hits.Length} tiles have type {Text.Quote(type)}; pass one with --tile:\n" +
            string.Join("\n", hits.Select(g => $"  {map.TileName(g)} used {Used(g)} times in this map")));
    }
}
