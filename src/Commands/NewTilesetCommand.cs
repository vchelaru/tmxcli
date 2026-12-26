using System.Text;

namespace TmxCli.Commands;

static class NewTilesetCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("new-tileset", argv, 2, "tile-size margin spacing name");
        var (image, output) = (args.Positional[0], args.Positional[1]);
        if (!output.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase)) throw new CliError($"the output must be a .tsx path: {output}");
        if (File.Exists(output)) throw new CliError($"{output} exists already; maps may use it, so change it with \"tmxcli tile\" and \"tmxcli terrain\" or pick another path");
        var (width, height) = CellBox.ParsePair(args.Require("tile-size"));
        if (width < 1 || height < 1) throw new CliError("--tile-size needs a width and height of at least 1 pixel");
        var (margin, spacing) = (Pixels("margin"), Pixels("spacing"));
        var name = args.Get("name") ?? Path.GetFileNameWithoutExtension(output);

        var picture = TilesetArt.Read(image);
        // As Tiled counts them: the margin is only taken off at the left and top.
        var (columns, rows) = ((picture.Width - margin + spacing) / (width + spacing), (picture.Height - margin + spacing) / (height + spacing));
        if (columns < 1 || rows < 1) throw new CliError($"{image} is {picture.Width}x{picture.Height}, too small for one tile");
        var notes = SheetGrid.Check(picture, width, height, margin, spacing).ToList();
        var (restX, restY) = (picture.Width - margin + spacing - columns * (width + spacing), picture.Height - margin + spacing - rows * (height + spacing));
        if (restX + restY > 0) notes.Add($"The image has {restX} pixels at the right and {restY} at the bottom that are no whole tile and aren't used");

        var source = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(output))!, Path.GetFullPath(image)).Replace('\\', '/');
        var gaps = (spacing > 0 ? $" spacing=\"{spacing}\"" : "") + (margin > 0 ? $" margin=\"{margin}\"" : "");
        File.WriteAllBytes(output, Encoding.Latin1.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<tileset version=\"1.10\" name=\"{XmlElement.EscapeAttribute(name)}\" tilewidth=\"{width}\" tileheight=\"{height}\"{gaps} tilecount=\"{columns * rows}\" columns=\"{columns}\">\n" +
            $" <image source=\"{XmlElement.EscapeAttribute(source)}\" width=\"{picture.Width}\" height=\"{picture.Height}\"/>\n</tileset>\n"));
        return string.Join("\n", [$"{columns * rows} tiles of {width}x{height}, {columns} columns, {rows} rows", .. notes]);

        int Pixels(string option) => args.Get(option) is not { } text ? 0 : int.TryParse(text, out var n) && n >= 0 ? n : throw new CliError($"--{option} takes a number of pixels, 0 or more: {text}");
    }
}
