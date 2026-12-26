using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace TmxCli;

class TmxMap
{
    public string File { get; }
    public string Source { get; }
    public XmlElement Element { get; }
    public int Width { get; }
    public int Height { get; }
    public int TileWidth { get; }
    public int TileHeight { get; }
    /// <summary>In firstgid order.</summary>
    public Tileset[] Tilesets { get; }
    /// <summary>In file order, so the first is drawn first.</summary>
    public Layer[] Layers { get; }

    /// <summary>Tile layers and object groups in file order.</summary>
    public IEnumerable<XmlElement> AnyLayers => Element.Children.Where(c => c.Name is "layer" or "objectgroup");
    public IEnumerable<XmlElement> Groups => Element.All("objectgroup");

    /// <summary>In file order.</summary>
    public MapObject[] Objects { get; }
    /// <summary>The attribute that holds an object's type in this map.</summary>
    public string TypeAttribute => TypeAttributeOf(Element, Objects.Select(o => o.Element));

    public CellBox Whole => new(0, 0, Width, Height);

    /// <summary>The file as Latin-1; see <see cref="XmlElement"/>.</summary>
    public static string ReadText(string file) =>
        System.IO.File.Exists(file) ? Encoding.Latin1.GetString(System.IO.File.ReadAllBytes(file)) : throw new CliError($"file not found: {file}");

    public TmxMap(string file) : this(file, ReadText(file)) { }

    /// <param name="source">The file's text as <see cref="ReadText"/> returns it, saved or not.</param>
    public TmxMap(string file, string source)
    {
        File = file;
        Source = source;
        Element = XmlElement.Parse(Source, file);
        if (Element.Name != "map") throw new CliError($"{file}: not a .tmx map");
        if (Element["orientation"] != "orthogonal") throw new CliError($"{file}: {Element["orientation"]} maps are not supported, only orthogonal");
        if (Element["infinite"] == "1") throw new CliError($"{file}: infinite maps are not supported; turn off Infinite in Tiled's map properties");
        foreach (var kind in new[] { "group", "imagelayer" })
            if (Element.First(kind) != null) throw new CliError($"{file}: <{kind}> layers are not supported");
        (Width, Height) = (int.Parse(Element["width"]!), int.Parse(Element["height"]!));
        (TileWidth, TileHeight) = (int.Parse(Element["tilewidth"]!), int.Parse(Element["tileheight"]!));
        Tilesets = [.. Element.All("tileset").Select(t => new Tileset(file, TileWidth, TileHeight, t)).OrderBy(t => t.FirstGid)];
        if (Tilesets.GroupBy(t => t.Name).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new CliError($"{file}: two tilesets are named {Text.Quote(twice.Key)}");
        Layers = [.. Element.All("layer").Select(ReadLayer)];
        Objects = [.. Groups.SelectMany(g => g.All("object").Select(o => new MapObject(g, o)))];
    }

    /// <summary>Tiled 1.9 wrote "class" for an object's or tile's type; every other version writes "type".</summary>
    public static string TypeAttributeOf(XmlElement root, IEnumerable<XmlElement> elements)
    {
        foreach (var e in elements)
        {
            if (e["type"] != null) return "type";
            if (e["class"] != null) return "class";
        }
        return root["version"] == "1.9" ? "class" : "type";
    }

    public MapObject FindObject(string id)
    {
        var hits = Objects.Where(o => $"{o.Id}" == id).ToArray();
        if (hits.Length == 1) return hits[0];
        throw new CliError(hits.Length == 0 ? $"{File}: no object has id {id}; \"tmxcli objects\" lists them" : $"{File}: {hits.Length} objects have id {id}; fix that in Tiled first");
    }

    Layer ReadLayer(XmlElement element)
    {
        var name = element["name"] ?? "";
        var data = element.First("data") ?? throw new CliError($"{File}: layer {Text.Quote(name)} has no <data>");
        var encoding = (data["encoding"] ?? "xml") + (data["compression"] is { Length: > 0 } c ? "+" + c : "");
        if (encoding is not ("base64+gzip" or "csv"))
            throw new CliError($"{File}: layer {Text.Quote(name)} is stored as {encoding}; only csv and base64+gzip are supported. Set Tile Layer Format to \"CSV\" or \"Base64 (gzip compressed)\" in Tiled's map properties");
        if (element["width"] != $"{Width}" || element["height"] != $"{Height}")
            throw new CliError($"{File}: layer {Text.Quote(name)} is {element["width"]}x{element["height"]} but the map is {Width}x{Height}");
        var gids = encoding == "csv" ? ReadCsv(name, data) : ReadGzip(name, data);
        if (gids.Length != Width * Height) throw new CliError($"{File}: layer {Text.Quote(name)} holds {gids.Length} cells, expected {Width * Height}");
        return new(name, element, gids);
    }

    uint[] ReadCsv(string layer, XmlElement data) => [.. Csv.CellSpans(Source, data).Select(span =>
        uint.TryParse(Source.AsSpan(span.Start, span.End - span.Start), NumberStyles.None, CultureInfo.InvariantCulture, out var gid) ? gid
            : throw new CliError($"{File}: layer {Text.Quote(layer)} has damaged tile data: expected a tile number, found \"{Source[span.Start..Math.Min(span.End, span.Start + 20)]}\""))];

    uint[] ReadGzip(string layer, XmlElement data)
    {
        var raw = new MemoryStream();
        try
        {
            using var gzip = new GZipStream(new MemoryStream(System.Convert.FromBase64String(Source[data.ContentStart..data.TextEnd])), CompressionMode.Decompress);
            gzip.CopyTo(raw);
        }
        catch (Exception e) when (e is FormatException or InvalidDataException) { throw new CliError($"{File}: layer {Text.Quote(layer)} has damaged tile data"); }
        if (raw.Length % 4 != 0) throw new CliError($"{File}: layer {Text.Quote(layer)} has damaged tile data");
        // Tiled stores the cells little-endian, which is what Windows uses.
        return MemoryMarshal.Cast<byte, uint>(raw.ToArray()).ToArray();
    }

    /// <summary>A tile layer.</summary>
    public Layer FindLayer(string name)
    {
        var element = Find("layer", Layers.Select(l => l.Element), name);
        return Layers.First(l => l.Element == element);
    }

    public XmlElement FindGroup(string name) => Find("object group", Groups, name);

    /// <summary>A tile layer or an object group.</summary>
    public XmlElement FindAnyLayer(string name) => Find("layer", AnyLayers, name);

    XmlElement Find(string kind, IEnumerable<XmlElement> elements, string name)
    {
        var all = elements.ToArray();
        var hits = all.Where(e => (e["name"] ?? "") == name).ToArray();
        if (hits.Length == 1) return hits[0];
        var label = $"{char.ToUpperInvariant(kind[0])}{kind[1..]}s";
        if (hits.Length == 0) throw new CliError($"{File}: no {kind} named {Text.Quote(name)}. {label}: {string.Join(", ", all.Select(e => Text.Quote(e["name"] ?? "")))}");
        throw new CliError($"{File}: {hits.Length} {kind}s are named {Text.Quote(name)}; rename one in Tiled first:\n" +
            string.Join("\n", hits.Select(e => $"  {(e.Name == "layer" ? "layer" : "object group")} {Array.IndexOf(all, e) + 1} of {all.Length} in file order, id {e["id"]}")));
    }

    public (Tileset Tileset, uint Id) TileOf(uint gid)
    {
        var bare = Gid.WithoutFlips(gid);
        var tileset = Tilesets.LastOrDefault(t => t.FirstGid <= bare) ?? throw new CliError($"{File}: gid {bare} belongs to no tileset");
        return (tileset, bare - tileset.FirstGid);
    }

    /// <summary>"Tile_Sheet:38", with "/HV" when flipped. Reads no tileset file.</summary>
    public string TileName(uint gid)
    {
        if (gid == 0) return "empty";
        var (tileset, id) = TileOf(gid);
        var flips = Gid.FlipLetters(gid);
        return $"{tileset.Name}:{id}{(flips == "" ? "" : "/" + flips)}";
    }

    public string? TypeOf(uint gid)
    {
        var (tileset, id) = TileOf(gid);
        return tileset.Details.Types.GetValueOrDefault(id);
    }

    /// <summary>The same tile as in another map, in this map's numbering.</summary>
    public uint Convert(TmxMap source, uint gid)
    {
        if (gid == 0 || source == this) return gid;
        var (tileset, id) = source.TileOf(gid);
        var mine = Tilesets.FirstOrDefault(t => t.Key == tileset.Key) ?? Tilesets.FirstOrDefault(t => t.IsCopyOf(tileset))
            ?? throw new CliError($"{File} doesn't use tileset {Text.Quote(tileset.Name)} ({tileset.Key}), which the box needs; " +
                (Tilesets.Any(t => t.Name == tileset.Name) ? "its own tileset of that name is another file with other content" : "add it with \"tmxcli map-tileset --add\" first"));
        return GidOf(mine, id) | Gid.FlipsOf(gid);
    }

    public Tileset FindTileset(string name) => Tilesets.FirstOrDefault(t => t.Name == name)
        ?? throw new CliError($"{File}: no tileset named {Text.Quote(name)}. Tilesets: {string.Join(", ", Tilesets.Select(t => Text.Quote(t.Name)))}");

    /// <summary>The gid of a tile written as "Tile_Sheet:38".</summary>
    public uint ParseTile(string tile)
    {
        var colon = tile.LastIndexOf(':');
        if (colon < 1 || !tile[(colon + 1)..].All(char.IsAsciiDigit) || !uint.TryParse(tile[(colon + 1)..], out var id))
            throw new CliError($"expected --tile <tileset>:<id>, such as Tile_Sheet:38: {tile}");
        var tileset = FindTileset(tile[..colon]);
        if (id >= tileset.Details.Count) throw new CliError($"tile id {id} is out of range; {Text.Quote(tileset.Name)} has ids 0..{tileset.Details.Count - 1}");
        return GidOf(tileset, id);
    }

    /// <summary>A tile's number in this map.</summary>
    public uint GidOf(Tileset tileset, uint id)
    {
        var gid = tileset.FirstGid + id;
        var owner = TileOf(gid).Tileset;
        return owner == tileset ? gid
            : throw new TilesetOverlapException($"{File}: tile {tileset.Name}:{id} can't be in this map yet, since its number {gid} belongs to {Text.Quote(owner.Name)}: {Text.Quote(tileset.Name)} has grown since the map was made");
    }

    /// <param name="inMap">Only those that the map's cells can hold; see <see cref="GidOf"/>.</param>
    public uint[] GidsOfType(string type, bool inMap = false)
    {
        var tiles = Tilesets.SelectMany(t => t.Details.Types.Where(p => p.Value == type).Select(p => (Tileset: t, Id: p.Key))).ToArray();
        if (tiles.Length > 0) return [.. tiles.Where(t => !inMap || TileOf(t.Tileset.FirstGid + t.Id).Tileset == t.Tileset).Select(t => GidOf(t.Tileset, t.Id))];
        var all = Tilesets.SelectMany(t => t.Details.Types.Values).Distinct().Order(StringComparer.Ordinal);
        throw new CliError($"{File}: no tile has type {Text.Quote(type)}. Types: {string.Join(", ", all)}");
    }
}
