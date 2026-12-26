# tmxcli

Command-line reader, renderer and editor for Tiled `.tmx` maps and `.tsx` tilesets, written in C#. Edits rewrite only the text that changes, so the rest of the file stays byte-identical.

Run `tmxcli --help` for the command list and `tmxcli <command> --help` for each command's options and an example. The help (`src/Help.cs`) is the only command reference; keep it current when changing a command.

Building, testing and releasing: [SETUP.md](SETUP.md). Working rules for Claude: [`.claude/skills/tmxcli/SKILL.md`](.claude/skills/tmxcli/SKILL.md), which also ships in the release zip.

`paint` draws or erases terrain of any shape, from a small text drawing or a surface in words: ponds, paths, and hills with slopes. It picks the edge, corner and slope tiles by the roles that `terrain` stored, or learns them from terrain in a map, and brings the collision along. Where the example mixes several tiles for the same place, so does `paint`.

`block`, `cut` and `move` edit terrain as shapes: they take corners, edges and collision from a block that is already in a map, so no tile ids or Tiled terrain sets are needed.

`new-tileset`, `tile`, `terrain` and `new-map` start from an image: they make a tileset, give its tiles types and collision shapes, and store which tiles are the edges, corners, inside and slopes of a terrain as Tiled terrain sets. A tile can have a role mirrored, stored as Tiled's allowed transformations. Shapes and roles, and the tiles that go below slopes, can be suggested from the art; `tileset --picture` shows them all for checking.

`map-tileset` adds, removes or swaps a tileset of a map, `replace` changes single tiles for others, and `refresh-tileset` follows a PNG that changed size, in the tileset and in the maps you name. `check` lists cells where art and collision disagree, with `--against` only the new ones, and gives the highest step up and the widest gap of a map seen from the side.

It is a general Tiled tool, with some support for FlatRedBall games: `render --glue` reads Glue screens, and `--collision` makes shapes from `*Collision` tile types the way FlatRedBall 1 or 2 does, whichever the map's project uses.

## Known limits

- Orthogonal, finite maps with CSV or base64 + gzip layers and single-image tilesets. Anything else is refused.
- Tile animations in a `.tsx` are edited with `aecli`. Tilesets embedded in a map can't be edited.
- `tile` gives a tile one collision shape, replacing any it has. `terrain` edits terrain sets of the type mixed with one terrain; others are listed only.
- `tile --shape auto` can't see a slope drawn in front of more ground, since the whole tile is painted. Give those with `--polygon`.
- `block` doesn't use the terrain sets yet.
- `object` can't rotate objects or edit ones that come from a template.
- `render --glue` only marks positions; it doesn't draw the items' art or read items from a base screen.
- `--collision` covers tile layers only. FlatRedBall 2 also makes collision from objects; the output says when a map has some.
- `block` paints rectangles, also in the style of a patch with an irregular outline. Slopes can't be examples. `cut` needs rectangles as examples.
- `render` draws objects only if they show a tile, ignores parallax, and refuses layers with a pixel offset.
