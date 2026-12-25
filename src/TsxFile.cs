namespace TmxCli;

/// <summary>A .tsx tileset that is listed or edited on its own, without a map.</summary>
class TsxFile
{
    public string File { get; }
    public string Source { get; }
    public XmlElement Element { get; }
    public uint Count { get; }
    public string TypeAttribute => TmxMap.TypeAttributeOf(Element, Tiles.Values);
    /// <summary>By id, in file order. Tiled lists only tiles that have something besides their picture.</summary>
    public Dictionary<uint, XmlElement> Tiles { get; } = [];

    public TsxFile(string file)
    {
        File = file;
        Source = TmxMap.ReadText(file);
        Element = XmlElement.Parse(Source, file);
        if (Element.Name != "tileset") throw new CliError($"{file}: not a .tsx tileset");
        if (Element.First("image") == null) throw new CliError($"{file}: image-collection tilesets are not supported");
        Count = uint.Parse(Element["tilecount"]!);
        foreach (var tile in Element.All("tile"))
            if (!Tiles.TryAdd(uint.Parse(tile["id"]!), tile)) throw new CliError($"{file}: tile {tile["id"]} is listed twice");
    }

    public uint ParseId(string id) => uint.TryParse(id, out var parsed) && parsed < Count ? parsed : throw new CliError($"expected a tile id from 0 to {Count - 1}: {id}");
}

class TsxEditor(TsxFile file) : TextEditor(file.Source, file.Element)
{
    public const string TileOrder = "id type class probability x y width height";

    /// <summary>Adds a tile element in id order.</summary>
    /// <param name="render">Makes the element's text from its lead.</param>
    public void AddTile(uint id, Func<string, string> render)
    {
        // After the tiles, Tiled writes only the wangsets.
        var next = file.Tiles.Where(t => t.Key > id).Select(t => t.Value).FirstOrDefault() ?? (file.Tiles.Count == 0 ? file.Element.First("wangsets") : null);
        var lead = ChildLead(file.Element);
        var text = lead + render(lead);
        if (next != null) Replace(LeadStart(next), LeadStart(next), text);
        else if (file.Tiles.Count > 0) Replace(file.Tiles.Values.Last().End, file.Tiles.Values.Last().End, text);
        else Append(file.Element, text);
    }

    public void Save(string path)
    {
        CheckOutput(path, file.File, ".tsx", "image", [file.Element.First("image")!["source"]!]);
        Write(path);
    }
}
