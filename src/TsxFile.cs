namespace TmxCli;

/// <summary>A .tsx tileset that is listed or edited on its own, without a map.</summary>
class TsxFile
{
    public string File { get; }
    public string Source { get; }
    public XmlElement Element { get; }
    public uint Count { get; }
    public int Columns { get; }
    public int TileWidth { get; }
    public int TileHeight { get; }
    public int Margin { get; }
    public int Spacing { get; }
    public string TypeAttribute => TmxMap.TypeAttributeOf(Element, Tiles.Values);
    /// <summary>By id, in file order. Tiled lists only tiles that have something besides their picture.</summary>
    public Dictionary<uint, XmlElement> Tiles { get; } = [];

    public TsxFile(string file) : this(file, TmxMap.ReadText(file)) { }

    /// <param name="source">The file's text, saved or not.</param>
    public TsxFile(string file, string source)
    {
        File = file;
        Source = source;
        Element = XmlElement.Parse(Source, file);
        if (Element.Name != "tileset") throw new CliError($"{file}: not a .tsx tileset");
        if (Element.First("image") == null) throw new CliError($"{file}: image-collection tilesets are not supported");
        (Count, var columns) = TilesetLayout.Read(Element, Path.GetFullPath(Element.First("image")!["source"]!, Path.GetDirectoryName(Path.GetFullPath(file))!));
        Columns = (int)columns;
        (TileWidth, TileHeight) = (int.Parse(Element["tilewidth"]!), int.Parse(Element["tileheight"]!));
        (Margin, Spacing) = (int.Parse(Element["margin"] ?? "0"), int.Parse(Element["spacing"] ?? "0"));
        foreach (var tile in Element.All("tile"))
            if (!Tiles.TryAdd(uint.Parse(tile["id"]!), tile)) throw new CliError($"{file}: tile {tile["id"]} is listed twice");
    }

    public static bool IsSame(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The tiles that --id and --box name, in id order.</summary>
    public uint[] ParseIds(Arguments args) => [.. (args.GetAll("id") ?? []).Select(ParseId).Concat((args.GetAll("box") ?? []).SelectMany(b => IdsIn(ParseBox(b)))).Distinct().Order()];

    /// <summary>A box of tiles on the image.</summary>
    public CellBox ParseBox(string box)
    {
        var rows = (int)(Count + Columns - 1) / Columns;
        if (box.Split(',').Select(p => int.TryParse(p, out var n) ? n : -1).ToArray() is not [>= 0 and var x, >= 0 and var y, > 0 and var w, > 0 and var h])
            throw new CliError($"expected --box x,y,w,h in whole tiles of the image, w and h > 0: {box}");
        return x + w <= Columns && y + h <= rows ? new(x, y, x + w, y + h) : throw new CliError($"box {box} is outside the tileset, which is {Columns} tiles wide and {rows} high");
    }

    public IEnumerable<uint> IdsIn(CellBox box) => from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width) let id = (uint)(y * Columns + x) where id < Count select id;

    /// <summary>A tile that can be mirrored: 142, 142/H, 142/V or 142/HV.</summary>
    public uint ParseTile(string text)
    {
        if (text.Split('/') is not [var id, var letters]) return ParseId(text);
        return ParseId(id) | letters.ToUpperInvariant() switch { "H" => Gid.H, "V" => Gid.V, "HV" or "VH" => Gid.H | Gid.V, _ => throw new CliError($"a mirrored tile is written {id}/H, {id}/V or {id}/HV: {text}") };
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

    public void CheckOutput(string path) => CheckOutput(path, file.File, ".tsx", "image", [file.Element.First("image")!["source"]!]);

    public void Save(string path)
    {
        CheckOutput(path);
        Write(path);
    }
}
