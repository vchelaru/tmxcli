namespace TmxCli.Commands;

static class TilesCommand
{
    // Plain ASCII first, then Latin, Greek and Cyrillic letters for boxes with many different tiles.
    static readonly char[] LegendChars =
    [
        .. "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789#@%&*+=?!$~^<>/|",
        .. Enumerable.Range(0xC0, 0x530 - 0xC0).Select(c => (char)c).Where(char.IsLetter),
    ];

    public static string Run(string[] argv)
    {
        var args = new Arguments("tiles", argv, 1, "layer box at");
        var map = new TmxMap(args.Positional[0]);
        var layer = map.FindLayer(args.Require("layer"));
        if (args.Has("at") && args.Has("box")) throw new CliError("give --at or --box, not both");
        if (args.Get("at") is { } at)
        {
            var cell = CellBox.ParseCell(map, at);
            return Describe(layer.Gids[cell.Top * map.Width + cell.Left]);
        }

        var box = args.Get("box") is { } b ? CellBox.Parse(map, b) : map.Whole;
        var rows = Enumerable.Range(box.Top, box.Height).Select(y => layer.Gids.AsSpan(y * map.Width + box.Left, box.Width).ToArray()).ToArray();
        var legend = rows.SelectMany(r => r).Where(g => g != 0).GroupBy(g => g).OrderByDescending(g => g.Count()).ToArray();
        if (legend.Length > LegendChars.Length) throw new CliError($"{legend.Length} different tiles don't fit one legend; use a smaller --box");
        var charOf = legend.Select((g, i) => (g.Key, LegendChars[i])).ToDictionary();
        charOf[0] = '.';
        var yWidth = $"{box.Bottom - 1}".Length;
        return string.Join("\n",
        [
            $"x0={box.Left}",
            .. rows.Select((row, i) => $"{$"{box.Top + i}".PadLeft(yWidth)} {string.Concat(row.Select(g => charOf[g]))}"),
            .. legend.Select(g => $"{charOf[g.Key]} {Describe(g.Key)} x{g.Count()}"),
        ]);

        string Describe(uint gid) => map.TileName(gid) + (gid != 0 && map.TypeOf(gid) is { } type ? " " + type : "");
    }
}
