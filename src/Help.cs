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
        --from <map.tmx>  The map the example blocks are in, if it isn't <in.tmx>. Both maps must use the same tilesets.
        --layer <name>    A layer the example is made of. Repeat for more. Without it the art is the visible layer that fills the box
                          and ends at most of its sides, and the collision comes from the hidden layers, such as GameplayLayer, that do too. The
                          output names the layers used and those left out.
        """;

    const string Thing = """
        A thing is everything in the box that isn't ground: its cells on all layers, such as a trunk and a treetop, its collision and the
        objects inside the box. Ground is a layer that is filled all around the box; a tile on it counts as part of the thing if it
        differs from the tiles around the box and isn't found elsewhere without the thing, or if the thing is all around it. The output lists what was taken and what
        was left, and why, and gives the command that takes the rest if it belongs to the thing. If the box cuts through the thing, the command stops and says where it goes on. A thing may touch something bigger,
        such as a tree at the edge of a forest: what the forest also has beside the box stays.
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
            Each layer shows its count of painted cells, and "hidden", "locked", opacity, tint, offset and parallax when set. "tmxcli objects" lists the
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
            "tmxcli render <map.tmx> <out.png> [--box x,y,w,h] [--layer <name>]... [--hidden] [--no-objects] [--glue <screen.glsj>] [--scale <n>] [--grid]\n                      [--collision [--outline] [--engine frb1|frb2] [--type <type>]...] [--layers <changes>] [--view <title>=<changes>]...\n       tmxcli render <map.tmx> <out.png> --ids --box x,y,w,h [--layer <name>]...",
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
            --grid           Put the numbers of the columns and rows along the edges, and a line every few cells, so that a cell can be read
                             off the picture. At --scale 2 or more every cell of 16 pixels has its number.
            --collision      Draw the collision shapes over the art, in a color per type, with a key below the picture. They come from the
                             shapes on the .tsx's tiles, as in the game, and from every tile layer, hidden ones too. A type counts if its
                             name ends in Collision or any of its tiles has a shape.
            --outline        Draw only the outlines of the collision, so that the art's colors stay visible.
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
                             A title that has "=" in it and no changes after it needs another "=" at its end.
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
            --type   Paint the tile that has this type. If several have it, it is the only one that the map uses already; if that isn't
                     one either, the command fails and lists them; pass one with --tile.
            --clear  Empty the cells.
            --flip   Any of the letters H, V, D. Without it the tile is painted unflipped.
            {{Tiles}}
            {{Coords}}
            {{Output}}
            """,
            "tmxcli set Level1Map.tmx Level1Map.tmx --layer GameplayLayer --box 10,5,3,1 --tile StandardTileset:0"),
        new("replace",
            "Paint tiles over with other tiles wherever they are in the map, a layer or a box",
            "tmxcli replace <in.tmx> <out.tmx> --tile <tileset>:<id>=<tileset>:<id>... [--layer <name>]... [--box x,y,w,h]",
            $$"""
            --tile <old>=<new>  Repeat for more. All are replaced at once, so A=B with B=A makes two tiles trade places. Flips are kept.
                                One that isn't there is refused.
            --layer <name>      Only on this layer. Repeat for more. Without it every tile layer counts, hidden ones too.
            Objects that show a tile stay as they are. "tmxcli map-tileset --swap" replaces a whole tileset.
            {{Tiles}}
            {{Coords}}
            {{Output}}
            """,
            "tmxcli replace Level1.tmx Level1.tmx --tile Tile_Sheet:38=Tile_Sheet:102 --tile Tile_Sheet:39=Tile_Sheet:103 --layer Ground"),
        new("paint",
            "Paint or erase terrain of any shape, such as a pond, a path or a hill with slopes",
            "tmxcli paint <in.tmx> <out.tmx> (--terrain <name> | --like x,y,w,h...) [--draw <rows> --at x,y | --profile <steps> --at x,y [--down-to <row>]] [--box x,y,w,h]... [--erase x,y,w,h]... [--open <sides>] [--decorate] [--to-layer <name>] [--from <map.tmx>] [--layer <name>]",
            $$"""
            Picks the edge, corner, inner corner, inside and slope tiles itself, repairs the same terrain beside the shape so that it joins, and
            sets the collision that goes with it on its own layer. A second run of the same command changes nothing.
            The shape, in which --draw and --profile go over --erase and --erase over --box:
            --draw <rows>     A picture of the shape, a character per cell, with rows on lines of their own or separated by |:
                                #  terrain        /  slope up to the right      .  leave as it is
                                -  erase          \  slope down to the right
                              Put it in single quotes. Side by side, // is one gentle slope of two cells, if the terrain has tiles for that. Go on
                              in the next row up for a longer slope. A slope needs terrain below it and at its high end.
            --at x,y          The cell of the drawing's top left character.
            --profile <steps> Instead of a drawing, the surface of wide ground from left to right: 'flat 4, up 2 over 8, flat 4, down 2 over 2, gap 3,
                              flat 2, down 1, flat 5'. "up 2 over 8" is a slope 2 cells high and 8 wide, "down 1" a wall, "gap 3" a pit. --at is the
                              ground's first top cell. The ground is filled down to the bottom of the map. Ground of the same terrain that is
                              higher than the surface or in a gap is cleared, with its collision. What hangs above it, such as a platform or
                              a ceiling, stays, and so do other layers. A wall of the same terrain that stands on the surface goes too, so
                              leave its columns out of the steps.
            --down-to <row>   Fill and clear a --profile only down to this row.
            --box, --erase x,y,w,h
                              Paint or erase a whole box. Repeat for more.
            --open <sides>    No edge at these sides of the shape, separated by commas: left, right, top, bottom. For a hill that stands on ground
                              on another layer, --open bottom. It counts for each cell of the shape, so overhangs inside it have no edge either.
            The tiles, one of:
            --terrain <name>  A terrain stored in the map's tileset with "tmxcli terrain"; "tmxcli tileset" lists them.
            --like x,y,w,h    Learn them from terrain in a map: a box around a whole hill, pond or patch, with a cell of what is around it.
                              Roles that it lacks come from other places in that map with the same terrain, which the output names. Repeat
                              it to choose them yourself. Of several kinds of terrain in the box, such as a hill on a floor, the biggest is
                              used and the output names the rest. Slopes are the cells with sloped collision.
            Where the example, or with --terrain the map, has several tiles for the same place, such as plain grass, a tuft and a stone along the
            top, they are mixed as there: about as often, in runs about as long, and what is made of several tiles stays whole. The output
            counts them. The same command always gives the same tiles, and ground that is there already keeps its own. With --terrain,
            a role whose tiles have a probability in the tileset ("tmxcli tile --probability") is mixed by that instead.
            --decorate        Also put things on the new ground that stand on the example's, or on this terrain in the map, about as often: tiles one
                              cell high right above the ground, on any visible layer, without collision or a type. Look at the result, since a
                              sign or a door counts too. The output of a paint without it names them.
            --to-layer <name> The layer to paint on. Without it, the one that has most of the terrain, the map's only one, or the example's.
            --from <map.tmx>  The map with the example, or with --terrain a map that shows its layer and collision when this one has none of it yet.
            --layer <name>    The layer the example's art is on, if the wrong one was found.
            Terrain goes on past the border of the map. Erased cells become empty, or the most common tile around the terrain on a filled layer.
            If a cell needs a tile that isn't there, nothing is painted. The message names the role and the
            cells, and shows the nearest shape that has all its tiles, if there is one that is much like it.
            Where no plain tile fits, a mirrored one is used if the tileset allows that or the map with the example does it. An edge is put
            upside down, as the top one below an overhang, only if the map has that very tile so or the tileset allows it ("tmxcli
            terrain --role <id>/V=bottom"), since grass would hang there. The output names those cells, and the places where hardly
            any of the terrain is seen since its edge tiles are mostly the ground around it.

            Example: a hill with a slope on each side, on ground whose top row is 17:
              tmxcli paint Level1.tmx Level1.tmx --terrain Grass --at 20,15 --draw '../##\..|./####\.'
            {{Coords}}
            {{Output}}
            """,
            "tmxcli paint Beach.tmx Beach.tmx --terrain Sand --at 10,8 --draw '.###.|#####|##.##'"),
        new("block",
            "Paint a block of terrain, such as a hill or platform, at any size in the style of one already in a map",
            "tmxcli block <in.tmx> <out.tmx> --like x,y,w,h... --box x,y,w,h [--from <map.tmx>] [--to-layer <name>] [--open <sides>] [--no-join] [--layer <name>]...",
            $$"""
            Corners, edges, inside and collision come from the example, so no tile ids are needed. A 3x3 example is enough for any bigger
            box if it is a rectangle with an edge on every side: its middle row and column are repeated. A size the example has no tiles for
            is refused; a pillar one cell wide or a strip one cell high usually needs an example that is that thin too.
            An example can also have an irregular outline, such as a pond or a patch of sand: give the box around the whole patch. Each cell
            then gets the tile of a cell with the same sides and inner corners. One patch seldom has them all, so give several --like boxes;
            when tiles are missing, the command names other patches in the map that have them. For an irregular shape or
            slopes use "tmxcli paint". An exact copy of a patch is "tmxcli copy" without --layer.
            {{Like}}
            --box x,y,w,h     Where to paint, at any size. An example without a bottom edge, such as a hill, needs a box that reaches the ground.
            --to-layer <name> The layer to paint the art on, if it isn't the one the example's art is on. Collision stays on its own layer.
            --open <sides>    Sides to leave without an edge because the block runs into something there: left, right, top, bottom, or
                              several with commas. The output says when a side has an edge against other tiles.
            --no-join         Give the block all its edges, and leave the terrain beside it alone. For a block that should look separate
                              from one it touches, or that ends at the border of the map.
            Terrain of the same tiles that the block touches on its own layer grows together with it: edges between them go away, on both
            sides. Inner corners get the plain inside tile, or their own tile if a patch with an irregular outline has it. An example with a plain bottom, such as a hill that stands in the ground, gives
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
            "Move a thing such as a tree, with all its layers and objects, or move and resize a block of terrain",
            "tmxcli move <in.tmx> <out.tmx> --box x,y,w,h --to x,y[,w,h] [--under <old.tmx>] [--like x,y,w,h...] [--from <map.tmx>] [--open <sides>] [--no-join] [--layer <name>]...",
            $$"""
            {{Thing}}
            Collision is moved with the thing, and ground that is solid elsewhere in the map gets its collision back.
            --box x,y,w,h     Around the thing. For a block of terrain with collision, such as a hill or platform, the box must fit its
                              outer edges exactly, without the part of the ground it stands on.
            --to x,y[,w,h]    The new place, and for a block of terrain its new size if that changes. A block is painted there as
                              "tmxcli block" does; things in the box, such as a ladder, go along if the size stays.
            --under <old.tmx> The map as it was before the block was painted, for example from "git show", in any folder. What it has there is put back.
                              Without it the block's own layer is left empty there, and collision under the block is put back where
                              the same art beside it in the row, or in the rest of the map, shows what it is. The output lists what was put back and what is unknown.
            --open, --no-join As in "tmxcli block".
            {{Like}}
            For move, --like only adds tiles that the block itself lacks, and --layer also moves only the parts of a thing on those layers.
            A block on a layer of its own can be moved without loss; one painted into the ground's layer leaves a hole.
            {{Coords}}
            {{Output}}
            """,
            "tmxcli move Level1.tmx Level1.tmx --box 50,13,6,6 --to 46,12,8,7"),
        new("copy",
            "Copy a thing such as a tree, or a box of one, several or all layers, within a map or from another map",
            "tmxcli copy <in.tmx> <out.tmx> [--layer <name>... | --all-layers | --map-layer <from>=<to>...] --box x,y,w,h --to x,y [--objects] [--to-layer <name>] [--from <source.tmx>] [--mirror h|v]",
            $$"""
            Without --layer, --all-layers or --map-layer it copies the thing in the box:
            {{Thing}}
            With one of those it reads --box from each layer and writes it with its top-left cell at --to. Flips are kept, and empty cells
            overwrite too. Prints the cells changed per layer.
            --layer <name>       Repeat for more. Each is written to the layer of the same name.
            --all-layers         Every tile layer of the map the box is read from, hidden ones such as GameplayLayer included. The
                                 command fails if <in.tmx> lacks one of the layers.
            --objects            Copy the objects in the box too. Copies get new ids and no name. Not with --mirror.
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
        new("insert",
            "Widen or heighten a map in the middle: insert columns or rows that continue what is there",
            "tmxcli insert <in.tmx> <out.tmx> (--columns <n> | --rows <n>) --at <position>",
            $$"""
            Everything from column or row <position> on moves over, objects included. The new cells continue the repeating pattern of each
            layer, such as a road, a forest or a wall with its collision, so no source columns have to be found and copied. <position> 0
            adds in front of the first, and the map's width or height adds after the last.
            Pick a place where nothing that should stay whole is cut, such as a tree or door. The output lists the things and patches it goes
            through, the rows of each layer that don't repeat there, and the rows whose new cells lack a tile that is on both sides. It
            names a place nearby that cuts nothing, if there is one, and says so when nothing needs to be fixed. It also says when a pattern doesn't line up again behind the new
            cells, and which counts would.
            {{Output}}
            """,
            "tmxcli insert Level1Map.tmx Level1Map.tmx --columns 16 --at 60"),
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
            "tmxcli batch <in.tmx> <out.tmx> (--file <path> | --stdin)\n       tmxcli batch <new.tmx> (--file <path> | --stdin), with new-map as the first line",
            $$"""
            Each line is a set, replace, paint, block, cut, move, copy, layer, resize, insert, object or map-tileset command without "tmxcli" and without the map paths:
              copy --all-layers --box 42,38,21,8 --to 42,24
              set --layer "Object Layer" --at 3,4 --clear
            To make a new map, give only its path and start with a line such as: new-map --like Level1.tmx --size 60,20
            Each command sees what the lines before it did. <out.tmx> is written once, after the last line, and is the same as if the
            commands had run one by one. If a line fails, the batch stops, names the line and writes nothing.
            Arguments split on spaces. Quote one that has spaces in double or single quotes; a backslash is an ordinary character.
            Blank lines and lines starting with # are ignored. Prints each line's number and result.
            {{Output}}
            """,
            "tmxcli batch Level1Map.tmx Level1Map.tmx --file edits.txt"),
        new("map-tileset",
            "Add a tileset to a map, remove one, or swap one for another",
            "tmxcli map-tileset <in.tmx> <out.tmx> (--add <set.tsx> | --remove <tileset> | --swap <tileset>=<new.tsx> [--layer <name>]...)",
            """
            --add <set.tsx>               Put it after the others. Its tiles must be the size of the map's cells.
            --remove <tileset>            Refused when a cell or object uses it; the message lists them.
            --swap <tileset>=<new.tsx>    Tile 5 becomes tile 5 of the new one, in all cells and objects. Refused when the new one has too few tiles.
                                          If the map has the new one too, the two become one. This also replaces a tileset that is stored in the map.
            --layer <name>                Swap only on this layer, and keep the old tileset for the others. Repeat for more.
            Tilesets behind one that needs more room get new numbers, along with their cells and objects; the output says so. Every command that
            edits a map does the same when a tileset has grown past the start of the next one and you use one of its new tiles.
            """,
            "tmxcli map-tileset Level1.tmx Level1.tmx --add Cave.tsx"),
        new("new-map",
            "Make an empty map with the layers and tilesets of another map, or from scratch",
            "tmxcli new-map <out.tmx> --like <map.tmx> [--size w,h] [--keep-layer <name>]... [--keep-border | --keep-side <sides>] [--tileset <set.tsx>]...",
            """
            Takes the other map's settings, properties, tilesets, layers and object groups, without any tiles or objects. <out.tmx> must be new.
            --size w,h             In cells. The other map's size by default.
            --keep-layer <name>    Take this layer's tiles over too, such as a background. Repeat for more.
            --keep-border          Take over the walls, floor and ceiling along the edges, on all layers: from each edge through the first
                                   rows or columns that are solid nearly all along.
                                   What is kept is made longer or shorter in the middle to fit --size, as "tmxcli insert" does.
            --keep-side <sides>    Like --keep-border for some of left, right, top and bottom, separated by commas. Leave bottom out to paint a floor
                                   of another shape.
            --tileset <set.tsx>    Also use this tileset. Repeat for more. Its tiles must be the size of the map's cells.
            For a game that has no map yet, give --size, --tileset and one or more --layer <name>, back to front, instead of --like.
            """,
            "tmxcli new-map Level3.tmx --like Level1.tmx --size 60,20 --tileset Cave.tsx"),
        new("new-tileset",
            "Make a .tsx tileset from a PNG",
            "tmxcli new-tileset <image.png> <out.tsx> --tile-size w,h [--margin <n>] [--spacing <n>] [--name <text>]",
            """
            --tile-size w,h    In pixels, the size of the cells of the maps that will use it.
            --margin <n>       Pixels before the first tile, at the left and at the top.
            --spacing <n>      Pixels between tiles.
            --name <text>      The file's name by default.
            Refuses a sheet whose pieces don't start on that one grid and lists them; cut such a sheet up first. <out.tsx> must be new, and
            stores the image's path from its own folder.
            Then "tmxcli tile" gives tiles their type and collision, "tmxcli terrain" says which are edges, corners and slopes, and
            "tmxcli tileset --picture" shows it all.
            """,
            "tmxcli new-tileset Cave.png Cave.tsx --tile-size 16,16"),
        new("refresh-tileset",
            "Bring a .tsx tileset, and the maps that use it, up to date after its PNG changed size",
            "tmxcli refresh-tileset <in.tsx> <out.tsx> [--map <map.tmx>]...",
            """
            Reads the PNG's size and corrects the image size, number of tiles and columns.
            Tile ids count along the rows of the image, so they change when the image gets wider or narrower. Everything in the tileset that names a
            tile then moves along: types, shapes, animations and terrains. This expects old tiles to be where they were on the PNG, with new ones
            added to the right or below; it can't see tiles that moved.
            --map <map.tmx>    Also change this map, in place, so it shows the same tiles as before. Repeat for each map that uses the tileset. <out.tsx>
                               must then be the input file. Do this in the same call, since the old width is gone afterwards. When ids change, maps in
                               the tileset's folder and below that aren't named are listed and nothing is written.
            Refuses when the image no longer reaches a tile that has data or is used in a named map.
            """,
            "tmxcli refresh-tileset Cave.tsx Cave.tsx --map Level1.tmx --map Level2.tmx"),
        new("tileset",
            "List or draw a .tsx tileset's tiles with their type, collision shape, terrain role, animation and properties",
            "tmxcli tileset <set.tsx> [--box x,y,w,h]... [--id <id>]... [--type <type>], or tmxcli tileset <set.tsx> --picture <out.png> [--box x,y,w,h] [--outline]",
            """
            Lists the tiles that have any of these. "animated" marks the tile that holds an animation; "aecli describe <set.tsx>" shows and
            "aecli edit" changes its frames. "Grass=top-left" is the tile's role in the terrain Grass, as "tmxcli terrain --help" explains them;
            a list of eight numbers is a terrain made in Tiled that isn't in those terms.
            "Grass/H=under:85" is its role when it is mirrored.
            A slope whose shape misses the next one by a few pixels is named at the end, with the command that corrects it.
            --picture <out.png>   Draw the tileset enlarged instead: every tile with its id above it, its collision shape in the color of its
                                  type, a yellow line beside each side where its terrain ends and a yellow square at an inner corner. Below
                                  the tiles is each slope on top of the tile that goes under it.
            --outline             Draw only the outlines of the collision, so that the art's colors stay visible.
            --box x,y,w,h         Only these tiles, in columns and rows of the image.
            """,
            "tmxcli tileset Cave.tsx --picture cave-check.png"),
        new("tile",
            "Change the type, collision shape, probability or custom properties of tiles in a .tsx tileset",
            "tmxcli tile <in.tsx> <out.tsx> (--id <id> | --box x,y,w,h)... [options]",
            $$"""
            The change applies to every map that uses the tileset.
            --box x,y,w,h                 All tiles in a box of the image, in columns and rows of tiles. Repeat for more, also with --id.
            --type <text>                 "" clears it.
            --shape <name>                The collision shape of each of the tiles: full, top-half, bottom-half, left-half, right-half or none.
                                          "auto" suggests one from the visible pixels, for each tile by itself: the whole tile, or the part on
                                          one side of a straight line, at any angle. It says how well each fits and leaves out those that don't.
            --polygon "x,y x,y x,y ..."   The corners of a convex shape in pixels, Y down, from the tile's corner. With a --box it is drawn over the
                                          whole box and each tile gets its part, so one polygon makes a slope that is several tiles long.
            --probability <number>        How often Tiled's random and terrain painting picks the tile. 1 is normal.
            {{Property}}
            A shape replaces all shapes that the tile has. The properties Name and ParentId are refused: aecli keeps animation names and groups
            in them. Use aecli for animations.
            Only the text that has to change is rewritten. <out.tsx> may be the same file as the input. It must sit in a folder from which
            the image path still resolves.
            """,
            "tmxcli tile Cave.tsx Cave.tsx --box 4,2,4,1 --type SolidCollision --polygon \"0,16 64,0 64,16\""),
        new("terrain",
            "Say which tiles are the edges, corners, inside and slopes of a terrain, for \"tmxcli paint\", or have it suggested",
            "tmxcli terrain <in.tsx> <out.tsx> --name <terrain> [(--box x,y,w,h | --id <id>)... [--from <map.tmx> [--layer <name>]...] [--fill <id>]] [--role <ids>=<role>]... [--remove <id>]... [--find-under]",
            """
            With only <in.tsx>, lists the terrains that are in it, what each still lacks, and which slopes or tiles below them don't fit.
            The roles are stored as Tiled's own terrain sets, which Tiled's terrain brush uses too.
            --name <terrain>        Such as Grass. A terrain that isn't there is added.
            --box, --id             The terrain's tiles, in columns and rows of the image or by id. Each one without a role gets one suggested; those
                                    that have one keep it. A tile whose collision shape is sloped becomes a slope, so set the shapes first. Of the
                                    others, those whose edge pixels go on from a slope's art are put under it.
            --from <map.tmx>        Suggest from how a map uses the tiles, which is surer than the art. Tiles it doesn't use go by the art. Give all
                                    the tiles that the terrain is made of, since a cell with any other tile counts as outside it.
            --layer <name>          Look only at this layer of that map. Repeat for more.
            --fill <id>             The plain inside tile that the art is compared with, if the wrong one was picked.
            --role <ids>=<role>     Set the role of a tile, or of several: --role 12,13=top. Repeat for more. Roles:
              fill                    inside, with the terrain on all sides
              top, left, top-left     the sides where the terrain ends, so top-left is an outer corner and left-right a pillar's middle
              inner-top-left          the terrain is on all four sides, but not in the cell up and to the left. Join with +: top+inner-bottom-left
              slope                   its collision shape tells the height at each side
              under:<id>[,<id>...]    goes below those slopes, whose art reaches into it. Slopes that share one such tile share all of them
                                    A mirrored tile is written 142/H, 142/V or 142/HV: --role 142/H=under:85. Its plain one gets the mirrored
                                    role, or keeps its own slopes. This allows mirrored tiles in the whole tileset, as Tiled's "Allowed
                                    Transformations" does, so any role without a tile then gets the mirrored one of the opposite role.
            --find-under            Look through the whole image for the tiles that go below the slopes, by comparing the edge pixels. A tile that is
                                    there already stays unless another one fits better, or the slope needs none. A mirrored tile is taken
                                    where it fits clearly better than any plain one.
            --remove <id>           Take a tile out of the terrain. Repeat for more.
            Each suggestion says what it comes from, and CHECK when that isn't clear. Look at "tmxcli tileset --picture" afterwards.
            Slopes are in a set of their own, "<terrain> slopes", so that Tiled's brush doesn't mix them with corners.
            Only the text that has to change is rewritten.
            """,
            "tmxcli terrain Cave.tsx Cave.tsx --name Rock --box 0,0,6,3 --role 14=inner-top-left"),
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
            "List the cells where terrain art and collision disagree, and the highest step and widest gap to jump",
            "tmxcli check <map.tmx> [--against <old.tmx>] [--max-step <cells>] [--max-gap <cells>] [--as <type>=<kind>]... [--box x,y,w,h] [--engine frb1|frb2] [--type <type>]...",
            $$"""
            Learns from the map which tiles are terrain: those that have collision in at least 80% of the cells where they are seen. Tiles
            that have it in at most 20% are scenery, such as backgrounds and decoration. Lists three kinds of cells:
              terrain without collision   A terrain tile is seen, but nothing collides. The inside of a platform with only one-way
                                          collision on top is left out.
              collision without terrain   Something collides, but there is only scenery or nothing to see.
              <type> inside terrain       A type that the map otherwise has only at the top of terrain, such as one-way collision, is below cells
                                          of a platform that have none.
            --against <old.tmx>  List only what is new since that version of the map, such as the file from before an edit. Columns and rows
                                 that were inserted or cut off since are matched first. New cells that continue what was listed before
                                 beside them are left out.
            Not every cell listed is a mistake: levels often have an invisible wall at the border. A tile that is wrong nearly everywhere can't be found this way, nor can one that the map mixes. Layers with parallax and
            hidden layers don't count as seen.
            For a map seen from the side it also says what has to be jumped, from the collision alone. How high and far a player jumps differs per
            game, so compare it with a level that is known to work. Places are the cells that one stands in before and after:
              highest step up   From ground to the top of a wall beside it or across a gap. Slopes are walked up. If platforms, a ladder or a way
                                around make it lower, the highest jump that is still needed counts. A platform helps if it is no farther to the
                                side than that jump is high. A wall at the map's side that is higher than wide isn't counted.
              widest gap        From one edge to the next ground, with nothing below to land on. A pit at the map's side is none. Platforms
                                split a gap if getting on them takes no jump higher than the gaps or the highest step.
            They count for the whole map or --box, also with --against. In a map seen from above they mean nothing.
            --max-step, --max-gap <cells>
                              Also list every step that is higher and every gap that is wider than this, such as 3 or 2.5.
            --as <type>=<kind>
                              What a tile type is: ground, one-way, ladder or none. Repeat for more. Without it that is read from words in the name,
                              such as Solid, JumpThrough, OneWay, Platform and Ladder, and the most common collision is ground. Others, such as
                              water and spikes, aren't counted. The output says how each was read.
            --engine, --type  How collision is made and which types to add, as in "tmxcli render".
            {{Coords}}
            """,
            "tmxcli check Level1Map.tmx --max-step 4 --max-gap 5"),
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
