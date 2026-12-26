---
name: tmxcli
description: "tmxcli, the command-line tool for reading, rendering and editing Tiled .tmx maps and .tsx tilesets. Triggers: inspecting or editing a .tmx or .tsx, what tile is at a cell, painting collision, copying tiles between levels, rendering a level to PNG, resizing a level, tile types, collision shapes and terrain, making a tileset from a PNG."
---

# tmxcli

Run `tmxcli --help`, then `tmxcli <command> --help` before using a command; the help is the only command reference. When a map job takes many calls or a one-off script, add the missing command or option first, with a help entry and a test, then use it. The source is https://github.com/vchelaru/tmxcli; a command to add goes in `src/Commands`.

## Working rules

- **Collision is usually on a hidden `GameplayLayer`.** `render` leaves it out unless you pass `--hidden` or `--layer GameplayLayer`.
- **Draw free shapes and slopes with `paint`.** `paint --terrain Grass --at 20,15 --draw '../##\..|./####\.'` makes a hill with a slope on each side; `paint --help` explains the characters. It needs a terrain stored with `terrain`, or `--like` with a box around such terrain. If it refuses because a role has no tile, first try a thicker shape: strips and spikes one cell wide need tiles that many sets lack. Read the notes it prints and look at a `render --collision`: they say which other terrain in the box it left out, which places in the map lent missing tiles, where something such as a shadow got a hole, and which `block` lines give the look of separate blocks where the game has no inner corners.
- **Edge tiles for maps from above often have the ground drawn in them.** A pond whose edge has grass gets a green ring on sand; it needs tiles made for sand.
- **Copy a rectangular hill, platform or wall with `block`.** Find a hill, platform or wall in one of the game's maps and paint more like it: `block --like 17,16,3,3 --box 50,13,6,6` brings the corners, edges and collision. `cut` makes a pit, `move` moves and resizes. Use `--no-join` when the new block should look separate from the terrain it touches. Give a hill a box that reaches the floor, since hills have no bottom edge. `block --help` has a worked example. Needing tile ids or edge positions for terrain means the wrong command.
- **Keep a shape that may move on a layer of its own**, in front of the ground (`--to-layer`). `move` then leaves the ground whole; a shape painted into the ground's layer leaves a hole.
- **Top-down maps: work with whole things.** Put the box around a tree, statue or sign and use `move` or `copy` without `--layer`: trunk, treetop, collision and objects go together and the ground stays. Read the "took" and "left there" lines, and run the `--layer` command it prints if something of the thing stayed behind.
- **Ponds, sand and paths with an irregular outline** are painted with `paint`.
- **To make a map wider or higher in the middle**, run `render --collision` and pick a column where only ground, roads and walls pass. Then use `insert --columns 16 --at 60`, look at the result, and fill the new area with `copy` and `block`. If it cuts a thing or can't continue something, use the `--at` in its second line. Copy in what it says the new cells lack where it should go on.
- **Move a room with one `copy --all-layers`**, reuse a room under other layer names with `copy --map-layer "Red_*=Blue_*"`, and put a job of several edits in one `batch` file: it writes the map once, or not at all if a line fails. `copy --mirror` turns existing rooms into new ones.
- **When code shows and hides layers, check every state in one picture**: `render --layers "-Door_*" --view "Closed=+Door_Shut*" --view "Open=+Door_* -Door_Shut*"` titles each one.
- **To check walls, use `render --collision`** instead of running the game. For layers that swap collision while playing, `=Door_Collision` in `--layers` or `--view` replaces the cells it covers. Check the `collision rule` line it prints: FlatRedBall 1 and 2 treat tiles without a shape differently, and a map copied out of its game needs `--engine`. It also names tile types it left out; add those the game collides with, such as `--type Ladder`.
- **To check that a new room end matches an original one**, `diff` the map with itself: `--box` is the original, `--to` the new one, plus `--mirror h` and, when their walls sit on different layers, `--collision`.
- **To copy how existing art is built, look at `render --ids --box`**, which puts every layer's tile ids and flips on the art, with cell numbers along the edges. Use `tiles` for text you search or compare.
- **Check every edit** with `diff` against the committed map (`git show HEAD:<path> > old.tmx`) and a `render` you look at.
- **Run `check --against old.tmx` after changing terrain**: it lists only what is new: ground without collision, invisible walls, and one-way collision inside terrain, also after an `insert`.
- **Read cells off `render --grid --scale 2`** instead of converting pixels. Add `--collision --outline` to see walls and the art's colors together.
- **Start a level like the others** with `new-map --like`, plus `--keep-layer` for the background and `--keep-border` for the outer walls. It can be the first line of a `batch`.
- **Before building platforms, measure the highest step without a ladder in one of the game's levels.** That is a height the player can surely jump.
- **To change the look of part of a map**, use `replace --tile old=new` for single tiles and `map-tileset --swap --layer` for a whole tileset on some layers.
- **Place enemies, doors and other objects by cell**: `object --copy 2 --cell 37,16` adds one more like object 2. `render` draws those that show a tile.
- **When several tiles share a type**, `set --type` takes the one that the map uses already. If that isn't a single one, it lists them; pass one with `--tile`.
- **Turn a sheet of ground pieces into a tileset in this order**: `new-tileset`, `tile --box --type --shape`, `terrain --box`, then look at `tileset --picture`. Shapes come before terrain, because a sloped shape is what makes a tile a slope there. Suggested shapes and roles are guesses, the ones without CHECK too; compare each with the picture before building with it.
- **After a tileset's PNG changes size, run `refresh-tileset` with every map that uses it, in one call.** A wider or narrower image changes the tile ids, and editing the size by hand loses the old width that the maps need. New art goes to the right of or below the old.
- **Tile animations in a `.tsx` belong to `aecli`.** `tmxcli tile` edits the rest of a tile.
- **Grow a level on the right and bottom if the game places things itself**, such as entities placed in Glue. Growing the left or top, or an `insert`, moves the tiles and the map's objects but not those.
- **An object name can be used once per map**, across all object groups; a second one crashes FlatRedBall games at load. `object` refuses it and `info` lists any already there. Leave objects unnamed unless code looks them up by name.
