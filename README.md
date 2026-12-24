# tmxcli

Command-line reader, renderer and editor for Tiled `.tmx` maps, written in C#. Edits rewrite only the text that changes, so the rest of the map stays byte-identical.

Run `tmxcli --help` for the command list and `tmxcli <command> --help` for each command's options and an example. The help (`src/Help.cs`) is the only command reference; keep it current when changing a command.

Building: [SETUP.md](SETUP.md).

## Known limits

- Orthogonal, finite maps with base64 + gzip layers and single-image tilesets. Anything else is refused.
- No editing of objects, `.tsx` files or the map size.
- `render` skips object groups and parallax, and refuses layers with a tint or pixel offset.
