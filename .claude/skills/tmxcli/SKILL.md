---
name: tmxcli
description: "tmxcli, the command-line tool for reading, rendering and editing Tiled .tmx maps and .tsx tilesets. Triggers: inspecting or editing a .tmx or .tsx, what tile is at a cell, painting collision, copying tiles between levels, rendering a level to PNG, resizing a level, tile types, collision shapes and terrain, making a tileset from a PNG."
---

# tmxcli

Run `tmxcli --help`, then `tmxcli <command> --help` before using a command; the help is the only command reference. When a map job takes many calls or a one-off script, add the missing command or option first, with a help entry and a test, then use it. The source is https://github.com/vchelaru/tmxcli; a command to add goes in `src/Commands`.

## Working rules

- **Collision is usually on a hidden `GameplayLayer`.** `render` leaves it out unless you pass `--hidden` or `--layer GameplayLayer`. `paint` changes only the layer it is given: a tile brings its own collision shape, and collision on another layer is painted there with a command of its own.
- **Draw ground, ponds, paths and slopes with `paint`.** `paint --terrain Grass --at 20,15 --draw '../##\..|./####\.'` makes a hill with a slope on each side; `paint --help` explains the characters. For wide ground, say the surface in words: `--profile 'flat 4, up 2 over 4, flat 4, gap 3, flat 5'`; ground of that terrain above the surface and in gaps goes. A hill that stands on ground on another layer needs `--open bottom`. It needs a terrain stored with `terrain`. If it refuses because a role has no tile, give a tile that role or draw a shape without it: strips and spikes one cell wide need tiles that many sets lack. Look at the result with `render`.
- **`paint` also takes corner sets, edge sets and sets with several colors made in Tiled**; `terrain <set.tsx>` lists them, and `--color` names the color. The transition goes in the cells around the drawing, so draw such a shape one cell smaller on each side than the art should be. A road (edge set) joins the `#` that are side by side.
- **Edge tiles for maps from above often have the ground drawn in them.** A pond whose edge has grass gets a green ring on sand; it needs tiles made for sand.
- **Keep a shape that may move on a layer of its own**, in front of the ground (`--to-layer`). `move` leaves empty cells behind, so a shape painted into the ground's layer leaves a hole.
- **`move` and `copy` take the cells in the box on the layers you name.** A tree or statue often has its trunk, treetop and collision on different layers: look at `tiles --box` or `render --ids --box` first, and name each one. `copy --objects` takes the objects too; `move` lists them and leaves them. `move` also names the tiles it replaced at the new place.
- **To make a map wider or higher in the middle**, use `insert --columns 16 --at 60`. The new cells are empty on every layer; fill them with `copy`, `paint` and `set`.
- **Move a room with one `copy --all-layers`**, reuse a room under other layer names with `copy --map-layer "Red_*=Blue_*"`, and put a job of several edits in one `batch` file: it writes the map once, or not at all if a line fails. `copy --mirror` turns existing rooms into new ones.
- **When code shows and hides layers, check every state in one picture**: `render --layers "-Door_*" --view "Closed=+Door_Shut*" --view "Open=+Door_* -Door_Shut*"` titles each one.
- **To check walls, use `render --collision`** instead of running the game. For layers that swap collision while playing, `=Door_Collision` in `--layers` or `--view` replaces the cells it covers. Check the `collision rule` line it prints: FlatRedBall 1 and 2 treat tiles without a shape differently, and a map copied out of its game needs `--engine`. It also names tile types it left out; add those the game collides with, such as `--type Ladder`.
- **To check that a new room end matches an original one**, `diff` the map with itself: `--box` is the original, `--to` the new one, plus `--mirror h` and, when their walls sit on different layers, `--collision`.
- **To copy how existing art is built, look at `render --ids --box`**, which puts every layer's tile ids and flips on the art, with cell numbers along the edges. Use `tiles` for text you search or compare.
- **Check every edit** with `diff` against the committed map (`git show HEAD:<path> > old.tmx`) and a `render` you look at.
- **Read cells off `render --grid --scale 2`** instead of converting pixels. Add `--collision --outline` to see walls and the art's colors together.
- **Start a level like the others** with `new-map --like`, plus `--keep-layer` for the background. It can be the first line of a `batch`.
- **Before building platforms, measure the highest step without a ladder in one of the game's levels.** That is a height the player can surely jump.
- **To change the look of part of a map**, use `replace --tile old=new` for single tiles and `map-tileset --swap --layer` for a whole tileset on some layers.
- **Place enemies, doors and other objects by cell**: `object --copy 2 --cell 37,16` adds one more like object 2. `render` draws those that show a tile.
- **When several tiles share a type**, `set --type` lists them and changes nothing; pass one with `--tile`.
- **Turn a sheet of ground pieces into a tileset in this order**: `new-tileset`, `tile --box --type --shape`, `terrain --role`, then look at `tileset --picture --outline`. Look at the picture first to choose the roles: it shows each tile with its id. Shapes come before terrain, because a slope's shape tells the height at each side. `terrain <set.tsx>` alone lists the roles that no tile has. Don't mirror tiles by hand with `set --flip`, which the next `paint` undoes: store them with `--role 142/H=under:85`.
- **After a tileset's PNG changes size, run `refresh-tileset` with every map that uses it, in one call.** A wider or narrower image changes the tile ids, and editing the size by hand loses the old width that the maps need. New art goes to the right of or below the old.
- **Tile animations in a `.tsx` belong to `aecli`.** `tmxcli tile` edits the rest of a tile.
- **Grow a level on the right and bottom if the game places things itself**, such as entities placed in Glue. Growing the left or top, or an `insert`, moves the tiles and the map's objects but not those.
- **FlatRedBall games crash at load when two objects in a map have the same name**, in any object group. Tiled allows it, so `object` and `copy` do too and say so; `info` lists such names. Leave objects unnamed unless code looks them up by name.
