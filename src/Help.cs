namespace TmxCli;

/// <summary>One command's help: Summary is its line in the overview, the rest prints with --help.</summary>
record CommandHelp(string Name, string Summary, string Usage, string Details, string Example);

/// <summary>The single source of truth for what each command does.</summary>
static class Help
{
    const string Coords = """
        Cells are x,y in tiles from the map's top-left corner, starting at 0. A box is x,y,w,h in tiles.
        """;

    const string Tiles = """
        A tile is written <tileset>:<id>, such as Tile_Sheet:38. The tileset is its .tsx file name without the extension
        (or its name when it is embedded in the map); the id is the one Tiled shows. "/HVD" after it means flipped
        horizontally, vertically, diagonally.
        """;

    const string Output = """
        Only the text that has to change is rewritten. <out.tmx> may be the same file as the input. It must sit in a folder
        from which the map's tileset paths still resolve.
        """;

    static readonly CommandHelp[] Commands =
    [
        new("info",
            "Print map size, tilesets, layers in file order, object groups and custom properties",
            "tmxcli info <map.tmx>",
            $$"""
            Layers and object groups are listed in file order: the first is drawn first, so later ones cover it.
            Each layer shows its count of painted cells, and "hidden", "locked", opacity, tint and parallax when set.
            """,
            "tmxcli info Level6Map.tmx"),
        new("tiles",
            "Print a box of a layer as a character grid with a legend, or one cell",
            "tmxcli tiles <map.tmx> --layer <name> [--box x,y,w,h | --at x,y]",
            $$"""
            {{Coords}} Without --box or --at the whole layer is printed.
            "." is an empty cell. The first line gives the x of the first column; each row starts with its y. The legend lists each
            character's tile, type and count. A flipped tile gets its own character.
            {{Tiles}}
            """,
            "tmxcli tiles Level6Map.tmx --layer GameplayLayer --box 10,5,30,20"),
        new("find",
            "List the cells that hold a tile type or a tile id",
            "tmxcli find <map.tmx> (--type <type> | --tile <tileset>:<id>) [--layer <name>]",
            $$"""
            Searches every layer, hidden ones included, unless --layer is given. Flipped tiles match too.
            Prints a count and bounds per layer, then one line per row: "12: 3-9,14" is y 12, x 3 to 9 and 14.
            {{Coords}}
            """,
            "tmxcli find Level6Map.tmx --type HomeBase"),
        new("render",
            "Render the map, a box or chosen layers to a PNG",
            "tmxcli render <map.tmx> <out.png> [--box x,y,w,h] [--layer <name>]... [--hidden]",
            $$"""
            Draws tile layers with their opacity, animated tiles at their first frame, at one image pixel per art pixel.
            --layer <name>   Draw only this layer, even if it is hidden. Repeat for more.
            --hidden         Also draw hidden layers, such as GameplayLayer.
            Object groups and parallax are not drawn.
            {{Coords}}
            """,
            "tmxcli render Level6Map.tmx out.png --box 10,5,30,20 --hidden"),
        new("set",
            "Paint or clear a cell or box",
            "tmxcli set <in.tmx> <out.tmx> --layer <name> (--at x,y | --box x,y,w,h) (--tile <tileset>:<id> | --type <type> | --clear) [--flip HVD]",
            $$"""
            --tile   Paint this tile.
            --type   Paint the tile that has this type. If several have it, the command fails and lists them; pass one with --tile.
            --clear  Empty the cells.
            --flip   Any of the letters H, V, D. Without it the tile is painted unflipped.
            {{Tiles}}
            {{Coords}}
            {{Output}}
            """,
            "tmxcli set Level6Map.tmx Level6Map.tmx --layer GameplayLayer --box 10,5,3,1 --tile StandardTileset:0"),
        new("copy",
            "Copy a box of a layer within a map or from another map",
            "tmxcli copy <in.tmx> <out.tmx> --layer <name> --box x,y,w,h --to x,y [--to-layer <name>] [--from <source.tmx>]",
            $$"""
            Reads --box from --layer and writes it with its top-left cell at --to. Flips are kept, and empty cells overwrite too.
            --to-layer <name>    Layer to write. Defaults to the --layer name.
            --from <source.tmx>  Read the box from this map instead of <in.tmx>. Tile ids are converted to <in.tmx>'s numbering; the
                                 command fails if <in.tmx> doesn't use a tileset the box needs.
            {{Coords}}
            {{Output}}
            """,
            "tmxcli copy Level6Map.tmx Level6Map.tmx --from Level8Map.tmx --layer Ground --box 0,0,8,6 --to 20,12"),
        new("layer",
            "Add, rename, move, remove, show or hide a tile layer",
            "tmxcli layer <in.tmx> <out.tmx> (--add | --rename | --move | --remove | --show | --hide) <name> [--name <new>] [--above <layer> | --below <layer>]",
            $$"""
            --add <name>      Add an empty layer. Goes above the topmost tile layer unless --above or --below is given.
            --rename <name>   Needs --name <new>.
            --move <name>     Needs --above or --below.
            --remove, --show, --hide <name>
            "Above" is later in the file, so drawn on top.
            {{Output}}
            """,
            "tmxcli layer MapFile.tmx MapFile.tmx --add Reveal_12 --above Reveal_11"),
        new("diff",
            "List the cells that differ between two maps, per layer",
            "tmxcli diff <a.tmx> <b.tmx>",
            $$"""
            Layers are matched by name and tiles by tileset name and id, so a different tileset order doesn't count as a change.
            Prints a count and bounds per layer, each change as "old -> new" with its cells, and the layers only one map has.
            Only cells are compared, not layer order, visibility or objects. The maps must be the same size. Reads no tileset files,
            so a map extracted with "git show" to any folder works.
            {{Coords}}
            """,
            "tmxcli diff old.tmx Level6Map.tmx"),
    ];

    public static CommandHelp? Find(string command) => Commands.FirstOrDefault(c => c.Name == command);

    public static string Overview()
    {
        var width = Commands.Max(c => c.Name.Length);
        var list = string.Join("\n", Commands.Select(c => $"  {c.Name.PadRight(width)}  {c.Summary}"));
        return $"""
            tmxcli - read, render and edit Tiled .tmx maps.

            Usage: tmxcli <command> [args]
                   tmxcli <command> --help    full usage, options and an example

            Commands:
            {list}

            Supports orthogonal, finite maps with base64+gzip layers. Anything else is refused with a message.
            It doesn't edit objects, .tsx files or the map size.
            """.ReplaceLineEndings("\n");
    }

    public static string For(CommandHelp c) =>
        $"{c.Summary}\n\nUsage: {c.Usage}\n\n{c.Details}\n\nExample:\n  {c.Example}".ReplaceLineEndings("\n");
}
