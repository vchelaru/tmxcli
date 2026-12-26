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

    const string Like = """
        --like x,y,w,h    The box of an example block. It must fit the block's outer edges exactly. Repeat it to give tiles that the first
                          block doesn't have; the first that has a tile wins.
        --from <map.tmx>  The map the example blocks are in, if it isn't <in.tmx>. Both maps must use the same tileset files.
        --layer <name>    A layer the example is made of. Repeat for more. Without it the art is the visible layer that fills the box
                          and ends at most of its sides, and the collision comes from the hidden layers, such as GameplayLayer, that do too. The
                          output names the layers used and those left out.
        """;

    const string Output = """
        Only the text that has to change is rewritten. <out.tmx> may be the same file as the input. It must sit in a folder
        from which the map's tileset paths still resolve.
        """;

    const string Property = """
        --prop <name>=<value>         Set a custom property. A new one is a string; write <name>:<type>=<value> for int, float, bool, color,
                                      file or object. An existing one keeps its type unless you give one. Repeat for more.
        --remove-prop <name>          Repeat for more.
        """;

    static readonly CommandHelp[] Commands =
    [
        new("info",
            "Print map size, tilesets, layers in file order, object groups and custom properties",
            "tmxcli info <map.tmx>",
            $$"""
            Layers and object groups are listed in file order: the first is drawn first, so later ones cover it.
            Each layer shows its count of painted cells, and "hidden", "locked", opacity, tint and parallax when set. "tmxcli objects" lists the
            objects themselves. Object names used twice are listed at the end, since they crash the game when it loads the map.
            """,
            "tmxcli info Level1Map.tmx"),
        new("tiles",
            "Print a box of a layer as a character grid with a legend, or one cell",
            "tmxcli tiles <map.tmx> --layer <name> [--box x,y,w,h | --at x,y]",
            $$"""
            {{Coords}} Without --box or --at the whole layer is printed.
            "." is an empty cell. The first line gives the x of the first column; each row starts with its y. The legend lists each
            character's tile, type and count. A flipped tile gets its own character.
            {{Tiles}}
            """,
            "tmxcli tiles Level1Map.tmx --layer GameplayLayer --box 10,5,30,20"),
        new("find",
            "List the cells that hold a tile type or a tile id",
            "tmxcli find <map.tmx> (--type <type> | --tile <tileset>:<id>) [--layer <name>]",
            $$"""
            Searches every layer, hidden ones included, unless --layer is given. Flipped tiles match too.
            Prints a count and bounds per layer, then one line per row: "12: 3-9,14" is y 12, x 3 to 9 and 14.
            {{Coords}}
            """,
            "tmxcli find Level1Map.tmx --type Door"),
        new("render",
            "Render the map, a box or chosen layers to a PNG",
            "tmxcli render <map.tmx> <out.png> [--box x,y,w,h] [--layer <name>]... [--hidden] [--no-objects] [--glue <screen.glsj>] [--scale <n>]\n                      [--collision [--engine frb1|frb2] [--type <type>]...] [--layers <changes>] [--view <title>=<changes>]...\n       tmxcli render <map.tmx> <out.png> --ids --box x,y,w,h [--layer <name>]...",
            $$"""
            Draws tile layers with their opacity and tint, animated tiles at their first frame, at one image pixel per art pixel unless --scale is given.
            --layer <name>   Draw only this layer, even if it is hidden. Repeat for more.
            --hidden         Also draw hidden layers, such as GameplayLayer, and hidden tile objects.
            --no-objects     Leave out the objects that show a tile, such as enemies and doors. They are drawn otherwise, where their group
                             is among the layers, but not with --layer or --ids. The output says how many were drawn.
            --glue <screen>  Mark where the items placed in this Glue screen sit, and print each one's number, name, type and cell.
                             "ON SolidCollision" means GameplayLayer is solid at the item's position. Only this file is read, so
                             items placed in the screen it inherits from are missing.
            --scale <n>      Enlarge the picture, markers included, 1 to 8 times with hard pixel edges.
            --collision      Draw the collision shapes over the art, in a color per type, with a key below the picture. They come from the
                             shapes on the .tsx's tiles, as in the game, and from every tile layer, hidden ones too. A type counts if its
                             name ends in Collision or any of its tiles has a shape.
            --type <type>    Also draw tiles of this type, such as Ladder or Water, as collision. Repeat for more. The output names the
                             types that the map has and that are not drawn.
            --engine frb1|frb2
                             How the game treats a tile without a shape whose type has shapes on other tiles: FlatRedBall 1 gives it no
                             collision, FlatRedBall 2 a full cell. Read from the closest .csproj above the map that references FlatRedBall
                             and is in its git repository or has it in its Content folder, so it is rarely needed. Without one it is frb2. The output says which was used.
            --layers "<changes>"
                             Show or hide layers by name: +<name> shows, -<name> hides, and * stands for any text. Applied in
                             order to the layers the map shows (all with --hidden), so "-Boots_* +Boots_Closed" shows just
                             that one of the Boots layers. Put a name with spaces in single quotes: "-'Tile Layer02'".
                             With --collision, -<name> also drops a layer's collision, +<name> brings it back, and =<name> makes a
                             layer replace the collision in the cells it covers, without drawing its art. Its tiles that have no
                             collision clear their cells. Write several = in the order they apply.
            --view "<title>=<changes>"
                             Repeat to put several views in one picture, each under its title. Each starts from what --layers left.
            --ids            Show which tile is where: one enlarged panel per tile layer, hidden ones included, with each cell's tile id at
                             its top and its flips (H, V, D) at its bottom. Cell x runs along the top and y down the side, so both can go
                             straight into set or copy. A panel's title gives its layer and tileset; if it mixes tilesets, a letter in each
                             cell says which. Prints the panels in order and the layers that are empty in the box. A box too big to read
                             is refused. --layer limits the panels. Opacity is ignored.
            Objects without a tile and parallax are not drawn. A tile object shows its icon in the map, which may not be what the game draws.
            {{Coords}}
            """,
            "tmxcli render Level1Map.tmx out.png --box 10,5,30,20 --hidden"),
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
            "tmxcli set Level1Map.tmx Level1Map.tmx --layer GameplayLayer --box 10,5,3,1 --tile StandardTileset:0"),
        new("block",
            "Paint a block of terrain, such as a hill or platform, at any size in the style of one already in a map",
            "tmxcli block <in.tmx> <out.tmx> --like x,y,w,h... --box x,y,w,h [--from <map.tmx>] [--to-layer <name>] [--open <sides>] [--no-join] [--layer <name>]...",
            $$"""
            Corners, edges, inside and collision come from the example, so no tile ids are needed. A 3x3 example is enough for any bigger
            box: its middle row and column are repeated. A size the example has no tiles for is refused; a pillar one cell wide or a strip one
            cell high usually needs an example that is that thin too.
            {{Like}}
            --box x,y,w,h     Where to paint, at any size. An example without a bottom edge, such as a hill, needs a box that reaches the ground.
            --to-layer <name> The layer to paint the art on, if it isn't the one the example's art is on. Collision stays on its own layer.
            --open <sides>    Sides to leave without an edge because the block runs into something there: left, right, top, bottom, or
                              several with commas. The output says when a side has an edge against other tiles.
            --no-join         Give the block all its edges, and leave the terrain beside it alone.
            Terrain of the same tiles that the block touches on its own layer grows together with it: edges between them go away, on both
            sides. Inner corners get the plain inside tile. An example with a plain bottom, such as a hill that stands in the ground, gives
            blocks without a bottom edge. There is no edge at the border of the map either, if the example shows how that looks and
            without --no-join.
            To let a block overlap other terrain without joining, as a hill in front of the ground, put it on a layer of its own.

            Example: a level's hill is at 17,16 and 3x3 cells big. Make one of 6x6 that stands in the ground, look at it, and move it:
              tmxcli block Level1.tmx Level1.tmx --like 17,16,3,3 --box 50,13,6,6
              tmxcli render Level1.tmx look.png --box 45,10,16,10 --collision --scale 2
              tmxcli move Level1.tmx Level1.tmx --box 50,13,6,6 --to 46,12,8,7
            {{Coords}}
            {{Output}}
            """,
            "tmxcli block Level1.tmx Level1.tmx --like 17,16,3,3 --box 50,13,6,6"),
        new("cut",
            "Cut a pit or gap into terrain and give the terrain around it edges",
            "tmxcli cut <in.tmx> <out.tmx> --box x,y,w,h --like x,y,w,h... [--from <map.tmx>] [--to-layer <name>] [--layer <name>]...",
            $$"""
            Empties the box on every layer that has terrain in it, whichever layer the example is on, and on the collision layers, so that
            art and collision go together. Terrain is the example's tiles and those that have collision nearly everywhere in the map;
            layers with only background or decoration in the box are left alone. The terrain beside the box gets the edge tiles that the
            examples show, so each kind of terrain that is cut through needs an example block with that edge. The output lists cells for
            which none has one; run the command again with one more --like to finish those.
            {{Like}}
            --to-layer <name> Cut the art of only this layer. Where another layer still has terrain in the box, the collision stays.
                              Needed only when the command can't tell which layer has the terrain.
            {{Coords}}
            {{Output}}
            """,
            "tmxcli cut Level1.tmx Level1.tmx --box 41,17,4,3 --like 17,16,3,3 --like 10,14,4,5"),
        new("move",
            "Move and resize a block of terrain, putting back what belongs under it",
            "tmxcli move <in.tmx> <out.tmx> --box x,y,w,h --to x,y[,w,h] [--under <old.tmx>] [--like x,y,w,h...] [--from <map.tmx>] [--open <sides>] [--no-join] [--layer <name>]...",
            $$"""
            --box x,y,w,h     The block. The box must fit its outer edges exactly, without the part of the ground it stands on.
            --to x,y[,w,h]    Its new place, and its new size if that changes. It is painted there as "tmxcli block" does.
            --under <old.tmx> The map as it was before the block was painted, for example from "git show". What it has there is put back.
                              Without it the block's own layer is left empty there, and collision under the block is put back where
                              the same art beside it in the row, or in the rest of the map, shows what it is. The output lists what was put back and what is unknown.
            --open, --no-join As in "tmxcli block".
            {{Like}}
            For move, --like only adds tiles that the block itself lacks. Objects and things on other layers, such as a ladder, are not moved.
            A block on a layer of its own can be moved without loss; one painted into the ground's layer leaves a hole.
            {{Coords}}
            {{Output}}
            """,
            "tmxcli move Level1.tmx Level1.tmx --box 50,13,6,6 --to 46,12,8,7"),
        new("copy",
            "Copy a box of one, several or all layers within a map or from another map",
            "tmxcli copy <in.tmx> <out.tmx> (--layer <name>... | --all-layers | --map-layer <from>=<to>...) --box x,y,w,h --to x,y [--to-layer <name>] [--from <source.tmx>] [--mirror h|v]",
            $$"""
            Reads --box from each layer and writes it with its top-left cell at --to. Flips are kept, and empty cells overwrite too.
            Prints the cells changed per layer.
            --layer <name>       Repeat for more. Each is written to the layer of the same name.
            --all-layers         Every tile layer of the map the box is read from, hidden ones such as GameplayLayer included. Objects
                                 are not copied. The command fails if <in.tmx> lacks one of the layers.
            --to-layer <name>    Layer to write instead. Only with a single --layer.
            --map-layer <from>=<to>
                                 Write layer <from> to layer <to>. One * in both stands for the same text: "Boots_*=Helmets_*" writes
                                 Boots_FG01 to Helmets_FG01. Repeat for more; a full name wins over a pattern. Alone it copies just the
                                 layers it matches; with --layer or --all-layers the others keep their names. The command never adds a
                                 layer: it fails if one is missing (add it first with "tmxcli layer", also in a batch), or if two
                                 layers would be written to the same one.
            --from <source.tmx>  Read the box from this map instead of <in.tmx>. Tile ids are converted to <in.tmx>'s numbering; the
                                 command fails if <in.tmx> doesn't use a tileset the box needs.
            --mirror h|v         Mirror the box left to right (h) or top to bottom (v): cells are reversed and each tile is flipped.
            {{Coords}}
            {{Output}}
            """,
            "tmxcli copy Level1Map.tmx Level1Map.tmx --from Level2Map.tmx --layer Ground --box 0,0,8,6 --to 20,12"),
        new("layer",
            "Add, rename, move or remove a tile layer or object group, or change its settings",
            "tmxcli layer <in.tmx> <out.tmx> (--add | --rename | --move | --remove | --show | --hide | --lock | --unlock | --set) <name> [options]",
            $$"""
            --add <name>      Add an empty tile layer, or an object group with --objects. A tile layer goes above the topmost tile layer
                              and an object group above everything, unless --above <layer> or --below <layer> is given.
                              A tile layer is stored in the format of the map's topmost tile layer, CSV or base64+gzip. If the map
                              has none, it is base64+gzip.
            --rename <name>   Needs --name <new>.
            --move <name>     Needs --above <layer> or --below <layer>.
            --remove, --show, --hide, --lock, --unlock <name>
            --set <name>      Needs one or more of these:
              --opacity <0..1>
              --tint <#rrggbb | #aarrggbb | none>
              --parallax <x,y>   1,1 is normal.
            "Above" is later in the file, so drawn on top.
            {{Output}}
            """,
            "tmxcli layer Level1Map.tmx Level1Map.tmx --add Clouds --above Trees"),
        new("resize",
            "Change the map's size, moving its content if asked",
            "tmxcli resize <in.tmx> <out.tmx> --size w,h [--anchor <where> | --offset x,y] [--crop]",
            $$"""
            --size w,h        The new size in tiles.
            --anchor <where>  The part of the map that stays at its edge: top-left (the default), top, top-right, left, center, right,
                              bottom-left, bottom or bottom-right. "right" adds or cuts columns on the left.
            --offset x,y      Move the content by this many tiles instead.
            --crop            Allow cutting off painted cells and objects. Without it the command fails and lists what would be lost.
            Growing or cutting on the left or top moves the content on the map, but not what the game places itself, such as entities put
            in the screen with Glue. Grow on the right and bottom, or move those too.
            Objects move with the tiles. One that is partly on the new map stays, and so does one that was already off the old map.
            {{Output}}
            """,
            "tmxcli resize Level1Map.tmx Level1Map.tmx --size 70,44 --anchor left"),
        new("objects",
            "List the objects of every object group, or of one",
            "tmxcli objects <map.tmx> [--group <name>]",
            """
            Prints each object's id, shape, tile (with the tile's type), name, type, place, size, points and custom properties. A tile object's cell is that of its bottom left corner. Places and sizes are in pixels from the
            map's top-left corner; points are relative to the object's place.
            """,
            "tmxcli objects Level1Map.tmx"),
        new("object",
            "Add, copy, place, change or remove an object, such as an enemy or door",
            "tmxcli object <in.tmx> <out.tmx> (--add <shape> --group <name> | --copy <id> | --set <id> | --remove <id>) [--cell x,y | --at x,y] [options]",
            $$"""
            --add <shape>   tile, rectangle, point, polygon or polyline. Needs a place, --tile for a tile, and --points for the last two.
            --copy <id>     Add another object like this one, such as one more enemy, at a new place. It has no name unless --name gives one,
                            and goes in the same group unless --group names another. The other options change the copy.
            --set <id>      Change what the options say. "tmxcli objects" shows the ids.
            Options:
            --cell x,y                    Put it in this cell. A tile object stands on the cell's bottom edge, a point goes in the middle, and
                                          anything else starts at the cell's top-left corner.
            --at x,y                      In pixels from the map's top-left corner. For a tile object this is its bottom left corner.
            --tile <tileset>:<id>         The tile a new tile object shows; "tmxcli tileset <set.tsx>" lists the tiles that have a type.
            --size w,h                    In pixels, for rectangles and tiles. A tile object is one cell big without it.
            --points "x,y x,y ..."        Relative to --at.
            --name <text>, --type <text>  "" clears it.
            {{Property}}
            A name that another object in the map has is refused, in any object group: the game would crash when it loads the map.
            Objects without a name are fine.
            Add, remove and change object groups with "tmxcli layer".
            {{Output}}
            """,
            "tmxcli object Level1Map.tmx Level1Map.tmx --add polygon --group \"Object Layer 1\" --at 80,368 --points \"0,0 0,80 48,80\" --type SlopeCollision --prop SpeedX:float=1"),
        new("batch",
            "Run several edit commands, one per line of a file or stdin, on one map",
            "tmxcli batch <in.tmx> <out.tmx> (--file <path> | --stdin)",
            $$"""
            Each line is a set, block, cut, move, copy, layer, resize or object command without "tmxcli" and without the map paths:
              copy --all-layers --box 42,38,21,8 --to 42,24
              set --layer "Object Layer" --at 3,4 --clear
            Each command sees what the lines before it did. <out.tmx> is written once, after the last line, and is the same as if the
            commands had run one by one. If a line fails, the batch stops, names the line and writes nothing.
            Arguments split on spaces. Quote one that has spaces in double or single quotes; a backslash is an ordinary character.
            Blank lines and lines starting with # are ignored. Prints each line's number and result.
            {{Output}}
            """,
            "tmxcli batch Level1Map.tmx Level1Map.tmx --file edits.txt"),
        new("tileset",
            "List a .tsx tileset's tiles that have a type, probability, animation, collision shape or custom property",
            "tmxcli tileset <set.tsx> [--id <id>]... [--type <type>]",
            "\"animated\" marks the tile that holds an animation; \"aecli describe <set.tsx>\" shows and \"aecli edit\" changes its frames.",
            "tmxcli tileset StandardTileset.tsx --type SolidCollision"),
        new("tile",
            "Change the type, probability or custom properties of tiles in a .tsx tileset",
            "tmxcli tile <in.tsx> <out.tsx> --id <id> [--id <id>]... [options]",
            $$"""
            The change applies to every map that uses the tileset.
            --type <text>                 "" clears it.
            --probability <number>        How often Tiled's random and terrain painting picks the tile. 1 is normal.
            {{Property}}
            The properties Name and ParentId are refused: aecli keeps animation names and groups in them. Use aecli for animations.
            Only the text that has to change is rewritten. <out.tsx> may be the same file as the input. It must sit in a folder from which
            the image path still resolves.
            """,
            "tmxcli tile StandardTileset.tsx StandardTileset.tsx --id 42 --id 43 --type SolidCollision"),
        new("diff",
            "List the cells that differ between two maps or two areas, per layer",
            "tmxcli diff <a.tmx> <b.tmx> [--box x,y,w,h [--to x,y] [--mirror h|v]] [--collision [--layers <changes>] [--type <type>]...] [--engine frb1|frb2]",
            $$"""
            Layers are matched by name and tiles by tileset name and id, so a different tileset order doesn't count as a change.
            Prints a count and bounds per layer, each change as "old -> new" with its cells, and the layers only one map has.
            Only cells are compared, not layer order, visibility or objects. Of maps that differ in size, only the area both have from the
            top left is compared, and the first line says so. Reads no
            tileset files unless --mirror or --collision is given, so a map extracted with "git show" to any folder works.
            --box x,y,w,h     Compare only this area of <a.tmx>.
            --to x,y          The top-left cell of the area of <b.tmx> to compare it with. Defaults to the same place. Give the same map
                              twice to compare two of its areas. Cells are listed where they are in <b.tmx>.
            --mirror h|v      Mirror <a.tmx>'s area first, as "tmxcli copy" does: "old" is what a mirrored copy would put there. A tile
                              whose flips differ but that looks the same, or has the same collision, is not listed.
            --collision       Compare the collision of all layers together instead of tiles, so it may be on different layers. Shows about
                              how much of the cell each type covers.
            --layers "<changes>"
                              Which layers' collision counts, with -, + and = as in "tmxcli render".
            --type <type>     Also compare tiles of this type as collision, as in "tmxcli render".
            --engine frb1|frb2
                              How collision is made, as in "tmxcli render", for --collision and --mirror. A map without a project, such as
                              one extracted with "git show", takes the other map's.
            {{Coords}}
            """,
            "tmxcli diff old.tmx Level1Map.tmx"),
        new("check",
            "List the cells where terrain art and collision disagree, such as an invisible wall or ground you fall through",
            "tmxcli check <map.tmx> [--box x,y,w,h] [--engine frb1|frb2] [--type <type>]...",
            $$"""
            Learns from the map which tiles are terrain: those that have collision in at least 80% of the cells where they are seen. Tiles
            that have it in at most 20% are scenery, such as backgrounds and decoration. Lists two kinds of cells:
              terrain without collision   A terrain tile is seen, but nothing collides. The inside of a platform with only one-way
                                          collision on top is left out.
              collision without terrain   Something collides, but there is only scenery or nothing to see.
            Not every cell listed is a mistake: levels often have an invisible wall at the border. Compare with the list from before an
            edit. A tile that is wrong nearly everywhere can't be found this way, nor can one that the map mixes. Layers with parallax and
            hidden layers don't count as seen.
            --engine, --type  How collision is made and which types to add, as in "tmxcli render".
            {{Coords}}
            """,
            "tmxcli check Level1Map.tmx"),
    ];

    public static CommandHelp? Find(string command) => Commands.FirstOrDefault(c => c.Name == command);

    public static string Overview()
    {
        var width = Commands.Max(c => c.Name.Length);
        var list = string.Join("\n", Commands.Select(c => $"  {c.Name.PadRight(width)}  {c.Summary}"));
        return $"""
            tmxcli - read, render and edit Tiled .tmx maps and .tsx tilesets.

            Usage: tmxcli <command> [args]
                   tmxcli <command> --help    full usage, options and an example

            Commands:
            {list}

            The path to write can also be given as --out <path> or -o <path>.
            Supports orthogonal, finite maps with CSV or base64+gzip layers. Anything else is refused with a message.
            Tile animations in a .tsx are edited with aecli.
            Source: https://github.com/vchelaru/tmxcli
            """.ReplaceLineEndings("\n");
    }

    public static string For(CommandHelp c) =>
        $"{c.Summary}\n\nUsage: {c.Usage}\n\n{c.Details}\n\nExample:\n  {c.Example}".ReplaceLineEndings("\n");
}
