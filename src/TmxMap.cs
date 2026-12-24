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

    public CellBox Whole => new(0, 0, Width, Height);

    /// <summary>The file as Latin-1; see <see cref="XmlElement"/>.</summary>
    public static string ReadText(string file) =>
        System.IO.File.Exists(file) ? Encoding.Latin1.GetString(System.IO.File.ReadAllBytes(file)) : throw new CliError($"file not found: {file}");

    public TmxMap(string file)
    {
        File = file;
        Source = ReadText(file);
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
    }

    Layer ReadLayer(XmlElement element)
    {
        var name = element["name"] ?? "";
        var data = element.First("data") ?? throw new CliError($"{File}: layer {Text.Quote(name)} has no <data>");
        var encoding = (data["encoding"] ?? "xml") + (data["compression"] is { Length: > 0 } c ? "+" + c : "");
        if (encoding != "base64+gzip")
            throw new CliError($"{File}: layer {Text.Quote(name)} is stored as {encoding}; only base64+gzip is supported. Set Tile Layer Format to \"Base64 (gzip compressed)\" in Tiled's map properties");
        if (element["width"] != $"{Width}" || element["height"] != $"{Height}")
            throw new CliError($"{File}: layer {Text.Quote(name)} is {element["width"]}x{element["height"]} but the map is {Width}x{Height}");
        var raw = new MemoryStream();
        try
        {
            using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(Source[data.ContentStart..data.ContentEnd])), CompressionMode.Decompress);
            gzip.CopyTo(raw);
        }
        catch (Exception e) when (e is FormatException or InvalidDataException) { throw new CliError($"{File}: layer {Text.Quote(name)} has damaged tile data"); }
        if (raw.Length != Width * Height * 4) throw new CliError($"{File}: layer {Text.Quote(name)} holds {raw.Length / 4} cells, expected {Width * Height}");
        // Tiled stores the cells little-endian, which is what Windows uses.
        return new(name, element, MemoryMarshal.Cast<byte, uint>(raw.ToArray()).ToArray());
    }

    public Layer FindLayer(string name)
    {
        var hits = Layers.Where(l => l.Name == name).ToArray();
        if (hits.Length == 1) return hits[0];
        if (hits.Length == 0) throw new CliError($"{File}: no layer named {Text.Quote(name)}. Layers: {string.Join(", ", Layers.Select(l => Text.Quote(l.Name)))}");
        throw new CliError($"{File}: {hits.Length} layers are named {Text.Quote(name)}; rename one in Tiled first:\n" +
            string.Join("\n", hits.Select(l => $"  layer {Array.IndexOf(Layers, l) + 1} of {Layers.Length} in file order, id {l.Element["id"]}")));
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

    /// <summary>The gid of a tile written as "Tile_Sheet:38".</summary>
    public uint ParseTile(string tile)
    {
        var colon = tile.LastIndexOf(':');
        if (colon < 1 || !tile[(colon + 1)..].All(char.IsAsciiDigit) || !uint.TryParse(tile[(colon + 1)..], out var id))
            throw new CliError($"expected --tile <tileset>:<id>, such as Tile_Sheet:38: {tile}");
        var tileset = Tilesets.FirstOrDefault(t => t.Name == tile[..colon])
            ?? throw new CliError($"{File}: no tileset named {Text.Quote(tile[..colon])}. Tilesets: {string.Join(", ", Tilesets.Select(t => Text.Quote(t.Name)))}");
        if (id >= tileset.Details.Count) throw new CliError($"tile id {id} is out of range; {Text.Quote(tileset.Name)} has ids 0..{tileset.Details.Count - 1}");
        return tileset.FirstGid + id;
    }

    public uint[] GidsOfType(string type)
    {
        var hits = Tilesets.SelectMany(t => t.Details.Types.Where(p => p.Value == type).Select(p => t.FirstGid + p.Key)).ToArray();
        if (hits.Length > 0) return hits;
        var all = Tilesets.SelectMany(t => t.Details.Types.Values).Distinct().Order(StringComparer.Ordinal);
        throw new CliError($"{File}: no tile has type {Text.Quote(type)}. Types: {string.Join(", ", all)}");
    }
}
