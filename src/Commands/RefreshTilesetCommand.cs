namespace TmxCli.Commands;

static class RefreshTilesetCommand
{
    const string TilesetOrder = "version tiledversion name class tilewidth tileheight spacing margin tilecount columns objectalignment tilerendersize fillmode backgroundcolor";

    public static string Run(string[] argv)
    {
        var args = new Arguments("refresh-tileset", argv, 2, "map");
        var file = new TsxFile(args.Positional[0]);
        var output = args.Positional[1];
        var editor = new TsxEditor(file);
        editor.CheckOutput(output);
        var maps = (args.GetAll("map") ?? []).Select(m => new TmxMap(m)).ToArray();
        if (maps.Length > 0 && !TsxFile.IsSame(output, file.File))
            throw new CliError("--map changes maps that use the tileset, so the output has to be the tileset itself");

        var image = file.Element.First("image")!;
        var picture = TilesetArt.Read(Path.GetFullPath(image["source"]!, Path.GetDirectoryName(Path.GetFullPath(file.File))!));
        var (columns, rows) = TilesetLayout.Of(picture.Width, picture.Height, file.TileWidth, file.TileHeight, file.Margin, file.Spacing);
        if (columns < 1 || rows < 1) throw new CliError($"the image is {picture.Width}x{picture.Height} now, too small for one tile");
        var count = (uint)(columns * rows);
        // A tile keeps its place on the image, so its id changes when there are more or fewer tiles in a row.
        uint NewId(uint id) => (uint)(id / file.Columns * columns + id % file.Columns);
        bool IsGone(uint id) => id % file.Columns >= columns || id / file.Columns >= rows;

        var references = References(file.Element).Select(r => (r.Element, r.Attribute, Id: uint.Parse(r.Element[r.Attribute]!))).ToArray();
        if (references.Where(r => IsGone(r.Id)).Select(r => r.Id).Distinct().Order().ToArray() is { Length: > 0 } gone)
            throw new CliError($"the image is {picture.Width}x{picture.Height} now and no longer reaches these tiles, which have data in the tileset: {string.Join(",", gone)}. " +
                "Clear it first with \"tmxcli tile\" and \"tmxcli terrain --remove\", or animations with aecli");
        foreach (var (element, attribute, id) in references)
            if (NewId(id) != id) editor.SetAttribute(element, attribute, $"{NewId(id)}", attribute);
        editor.SetOrRemoveAttribute(file.Element, "tilecount", $"{count}", TilesetOrder);
        editor.SetOrRemoveAttribute(file.Element, "columns", $"{columns}", TilesetOrder);
        editor.SetOrRemoveAttribute(image, "width", $"{picture.Width}", "format source trans width height");
        editor.SetOrRemoveAttribute(image, "height", $"{picture.Height}", "format source trans width height");

        var results = new List<string> { editor.HasEdits ? $"{file.Count} tiles in {file.Columns} columns became {count} in {columns}" : "the tileset already matches its image" };
        var edited = new List<(TmxMap Map, MapEditor Editor)>();
        foreach (var map in maps)
        {
            var tileset = map.Tilesets.FirstOrDefault(t => t.IsFile(file.File)) ?? throw new CliError($"{map.File} doesn't use {file.File}");
            if (TilesetNumbers.Uses(map, tileset, IsGone) is { Length: > 0 } uses)
                throw new CliError($"the image is {picture.Width}x{picture.Height} now and no longer reaches tiles that {map.File} uses:\n{string.Join("\n", uses)}");
            var mapEditor = new MapEditor(map);
            var result = new TilesetNumbers(map) { CountOf = t => t == tileset ? count : t.Details.Count, Move = (t, id) => (t, t == tileset ? NewId(id) : id) }.Write(mapEditor);
            edited.Add((map, mapEditor));
            results.Add($"{map.File}: {(result == "" ? "nothing to change" : result)}");
        }
        if (columns != file.Columns)
        {
            var others = OtherMaps().ToArray();
            if (others.Length > 0)
                throw new CliError($"the image has {columns} tiles in a row instead of {file.Columns}, so tile ids change, and maps that aren't changed along with the tileset would show the wrong tiles. " +
                    $"Name these too, each with --map:\n{string.Join("\n", others.Select(o => "  " + o))}");
            results.Add("Tile ids changed. No other map in the tileset's folder uses it; one elsewhere would show the wrong tiles");
        }

        if (editor.HasEdits || maps.Length == 0) editor.Save(output);
        foreach (var (map, mapEditor) in edited) if (mapEditor.HasEdits) mapEditor.Save(map.File);
        return string.Join("\n", results);

        // Maps in the tileset's folder and below that use it and weren't named.
        IEnumerable<string> OtherMaps()
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(file.File))!;
            var named = maps.Select(m => Path.GetFullPath(m.File)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.EnumerateFiles(folder, "*.tmx", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
                if (!named.Contains(path) && TmxMap.ReadText(path) is var text && text.Contains(Path.GetFileName(file.File), StringComparison.OrdinalIgnoreCase)
                    && XmlElement.Parse(text, path).All("tileset").Any(t => t["source"] is { } source && TsxFile.IsSame(Path.GetFullPath(source, Path.GetDirectoryName(path)!), file.File))) yield return path;
        }
    }

    /// <summary>Every place in a tileset that holds a tile's id.</summary>
    static IEnumerable<(XmlElement Element, string Attribute)> References(XmlElement tileset)
    {
        foreach (var tile in tileset.All("tile"))
        {
            yield return (tile, "id");
            foreach (var frame in tile.First("animation")?.All("frame") ?? []) yield return (frame, "tileid");
        }
        foreach (var terrain in tileset.First("terraintypes")?.All("terrain") ?? []) if (HasTile(terrain)) yield return (terrain, "tile");
        foreach (var set in tileset.First("wangsets")?.All("wangset") ?? [])
        {
            if (HasTile(set)) yield return (set, "tile");
            foreach (var child in set.Children)
                if (child.Name == "wangtile") yield return (child, "tileid");
                else if (HasTile(child)) yield return (child, "tile");
        }

        // -1 is for none.
        static bool HasTile(XmlElement element) => element["tile"] is not (null or "-1");
    }
}
