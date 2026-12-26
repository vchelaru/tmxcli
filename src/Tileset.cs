namespace TmxCli;

/// <summary>A tileset as the map lists it. Its details are read from the .tsx only when a command needs them.</summary>
class Tileset(string mapFile, int tileWidth, int tileHeight, XmlElement element)
{
    TilesetDetails? details;

    public uint FirstGid { get; } = uint.Parse(element["firstgid"]!);
    /// <summary>The .tsx path as written in the map, or null when the tileset is embedded.</summary>
    public string? Source => element["source"];
    /// <summary>The .tsx file name without its extension, or an embedded tileset's name.</summary>
    public string Name { get; } = element["source"] is { } source ? Path.GetFileNameWithoutExtension(source) : element["name"] ?? "";
    /// <summary>The path, relative to the map, that has to resolve for the map to load.</summary>
    public string? RelativePath => Source ?? element.First("image")?["source"];

    public TilesetDetails Details => details ??= ReadDetails();

    /// <summary>What makes two maps' tilesets the same one: the .tsx file, or an embedded tileset's name, image and layout.</summary>
    public string Key => Source != null
        ? Resolve(mapFile, Source).ToLowerInvariant()
        : $"embedded {Name}, {Details.Image.ToLowerInvariant()}, {Details.Count} tiles, {Details.Columns} columns";

    static string Resolve(string fromFile, string path) => Path.GetFullPath(path, Path.GetDirectoryName(Path.GetFullPath(fromFile))!);

    TilesetDetails ReadDetails()
    {
        var file = mapFile;
        var tileset = element;
        if (Source != null)
        {
            file = Resolve(mapFile, Source);
            if (!File.Exists(file)) throw new CliError($"{mapFile}: tileset file not found: {file}");
            tileset = XmlElement.Parse(TmxMap.ReadText(file), file);
            if (tileset.Name != "tileset") throw new CliError($"{file}: not a .tsx tileset");
        }
        var image = tileset.First("image") ?? throw new CliError($"{file}: tileset {Text.Quote(Name)} has no single image; image-collection tilesets are not supported");
        if (tileset["tilewidth"] != $"{tileWidth}" || tileset["tileheight"] != $"{tileHeight}")
            throw new CliError($"{file}: tileset {Text.Quote(Name)} has {tileset["tilewidth"]}x{tileset["tileheight"]} tiles but the map grid is {tileWidth}x{tileHeight}");
        if (tileset.First("tileoffset") != null) throw new CliError($"{file}: a tileset with a tile offset is not supported");

        var types = new Dictionary<uint, string>();
        var firstFrames = new Dictionary<uint, uint>();
        var objects = new Dictionary<uint, MapObject[]>();
        foreach (var tile in tileset.All("tile"))
        {
            var id = uint.Parse(tile["id"]!);
            var type = tile["type"] ?? tile["class"];
            if (!string.IsNullOrEmpty(type)) types[id] = type;
            if (tile.First("animation")?.First("frame") is { } frame) firstFrames[id] = uint.Parse(frame["tileid"]!);
            if (tile.First("objectgroup") is { } group && group.All("object").Select(o => new MapObject(group, o)).ToArray() is { Length: > 0 } shapes) objects[id] = shapes;
        }
        return new(uint.Parse(tileset["tilecount"]!), uint.Parse(tileset["columns"]!), Resolve(file, image["source"]!), types, firstFrames, objects,
            int.Parse(tileset["margin"] ?? "0"), int.Parse(tileset["spacing"] ?? "0"));
    }
}

/// <param name="Types">Collision or other type by tile id, for tiles that have one.</param>
/// <param name="FirstFrames">The tile an animated tile shows first, by tile id.</param>
/// <param name="Objects">The collision shapes by tile id, for tiles that have some.</param>
record TilesetDetails(uint Count, uint Columns, string Image, Dictionary<uint, string> Types, Dictionary<uint, uint> FirstFrames, Dictionary<uint, MapObject[]> Objects, int Margin, int Spacing);
