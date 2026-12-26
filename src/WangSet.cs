namespace TmxCli;

/// <summary>A terrain set of a tileset, which Tiled stores as a wangset.</summary>
/// <remarks>
/// A terrain that this tool writes is two sets. The one with the terrain's name has the flat tiles, one color, and a wangid per role.
/// The one named "&lt;terrain&gt; slopes" is apart so that Tiled's terrain brush doesn't take a slope for a corner. A slope's wangid says
/// which sides and corners of its cell are solid all along, by its collision shape. A tile that belongs under a slope has a color of its
/// own on its top side, and the slope has the same color on its bottom side.
/// </remarks>
class WangSet
{
    const string Suffix = " slopes";
    public const int Bottom = 4, Top = 0;

    public XmlElement Element { get; }
    public string Name { get; }
    /// <summary>In id order, as Tiled writes them. Colors count from 1.</summary>
    public SortedDictionary<uint, int[]> Tiles { get; } = [];
    public string[] Colors { get; }

    public bool IsSlopes => Name.EndsWith(Suffix, StringComparison.Ordinal);
    public string Terrain => IsSlopes ? Name[..^Suffix.Length] : Name;

    /// <summary>Whether its tiles can have roles.</summary>
    public bool HasRoles => Element["type"] == "mixed" && (IsSlopes || Colors.Length == 1);

    WangSet(XmlElement element, string file)
    {
        Element = element;
        Name = element["name"] ?? "";
        Colors = [.. element.All("wangcolor").Select(c => c["name"] ?? "")];
        foreach (var tile in element.All("wangtile"))
        {
            var id = (tile["wangid"] ?? "").Split(',').Select(n => int.TryParse(n, out var color) ? color : -1).ToArray();
            if (id.Length != 8 || id.Any(c => c < 0)) throw new CliError($"{file}: terrain set {Text.Quote(Name)} is in the format of Tiled 1.4 or older; save the tileset in a newer Tiled first");
            Tiles[uint.Parse(tile["tileid"]!)] = id;
        }
    }

    public static WangSet[] AllOf(TsxFile file) => AllOf(file.Element, file.File);

    public static WangSet[] AllOf(XmlElement tileset, string file) => [.. (tileset.First("wangsets")?.All("wangset") ?? []).Select(s => new WangSet(s, file))];

    public static string SlopesOf(string terrain) => terrain + Suffix;

    public XmlElement? TileElement(uint id) => Element.All("wangtile").FirstOrDefault(t => t["tileid"] == $"{id}");

    /// <summary>"top", "slope", "under 36", or the wangid when it is none that a role has.</summary>
    public string Describe(uint id)
    {
        var wangId = Tiles[id];
        if (HasRoles && IsSlopes)
            return wangId[Top] > 1 ? $"under {string.Join(",", Tiles.Where(t => t.Value[Bottom] == wangId[Top]).Select(t => t.Key))}" : "slope";
        return HasRoles && TerrainRole.Of(wangId, 1) is { } role ? $"{role}" : $"[{string.Join(",", wangId)}]";
    }
}

/// <summary>Changes the roles of a terrain's tiles, one at a time, each on the text that the one before left.</summary>
class TerrainEditor(TsxFile original, string terrain)
{
    static readonly string[] Palette = ["#ff0000", "#00ff00", "#0000ff", "#ff7700", "#00e9ff", "#ff00d8", "#ffff00", "#a000ff", "#00a090", "#807040"];

    public TsxFile File { get; private set; } = original;

    public WangSet? Set(bool slopes) => WangSet.AllOf(File).FirstOrDefault(s => s.Name == (slopes ? WangSet.SlopesOf(terrain) : terrain));

    public uint[] Slopes => [.. Set(true)?.Tiles.Where(t => t.Value[WangSet.Top] <= 1).Select(t => t.Key) ?? []];

    /// <summary>The tiles that go below slopes, with those slopes.</summary>
    public Dictionary<uint, uint[]> Under => Set(true)?.Tiles.Where(t => t.Value[WangSet.Top] > 1).ToDictionary(t => t.Key, t => SlopesOver(t.Value[WangSet.Top])) ?? [];

    public string? RoleOf(uint id) => new[] { Set(false), Set(true) }.OfType<WangSet>().FirstOrDefault(s => s.Tiles.ContainsKey(id))?.Describe(id);

    public void Put(uint id, TerrainRole role) => Place(id, slopes: false, role.WangId(1));

    /// <summary>Marks a tile as a slope. Its shape tells the solid sides.</summary>
    public void PutSlope(uint id)
    {
        var shape = TileShape.Of(File.Tiles.GetValueOrDefault(id));
        if (shape is not { IsSlope: true })
            throw new CliError($"tile {id} has no sloped collision shape, which tells how high the slope is at its sides; give it one first with \"tmxcli tile --id {id} --shape auto\" or --polygon");
        int[] wangId = [.. new SlopeTile(shape, File.TileWidth, File.TileHeight).Solid.Select(s => s ? 1 : 0)];
        if (Set(true)?.Tiles.GetValueOrDefault(id) is { } old && old[WangSet.Bottom] > 1) wangId[WangSet.Bottom] = old[WangSet.Bottom];
        Place(id, slopes: true, wangId);
    }

    /// <summary>Marks a tile as the one that goes below these slopes, where their art reaches into the next cell.</summary>
    public void PutUnder(uint id, uint[] slopes)
    {
        var set = Set(true);
        foreach (var slope in slopes)
            if (set?.Tiles.ContainsKey(slope) != true || set.Tiles[slope][WangSet.Top] > 1) throw new CliError($"tile {slope} isn't a slope of {Text.Quote(terrain)} yet; add --role {slope}=slope before --role {id}=under:{slope}");
        // Slopes with the same color have all their tiles in common. One that no other tile has says nothing.
        var joint = slopes.Select(s => set!.Tiles[s][WangSet.Bottom]).Where(c => c > 1 && OthersUnder(c).Length > 0).Distinct().ToArray();
        if (joint.Length > 1) throw new CliError($"the slopes {string.Join(",", slopes)} have different tiles under them already, {string.Join(" and ", joint.Select(c => string.Join(",", OthersUnder(c))))}, and one tile can only be under slopes that share all of theirs; give tile {id} to one of them, or take the others out with --remove first");
        var color = joint.Length == 1 ? joint[0] : slopes.Select(s => set!.Tiles[s][WangSet.Bottom]).FirstOrDefault(c => c > 1, set!.Colors.Length + 1);
        uint[] apart = [.. SlopesOver(color).Except(slopes)];
        if (apart.Length > 0)
        {
            // The color was named after its first slope, which may be one of those that leave.
            if (set!.Element.All("wangcolor").ElementAt(color - 1) is var old && slopes.Any(s => old["name"] == $"under {s}")) Apply(editor => editor.SetAttribute(old, "name", $"under {apart[0]}", "name"));
            set = Set(true);
            color = set!.Colors.Length + 1;
        }
        if (color > set!.Colors.Length) AddColor(set, $"under {slopes[0]}", color);
        foreach (var slope in slopes)
        {
            var wangId = (int[])Set(true)!.Tiles[slope].Clone();
            wangId[WangSet.Bottom] = color;
            Place(slope, slopes: true, wangId);
        }
        // Its top corners continue the slope's bottom corners.
        var above = Set(true)!.Tiles[slopes[0]];
        Place(id, slopes: true, [color, above[3], 1, 1, 1, 1, 1, above[5]]);

        uint[] OthersUnder(int color) => [.. Set(true)!.Tiles.Where(t => t.Value[WangSet.Top] == color && t.Key != id).Select(t => t.Key)];
    }

    /// <summary>Leaves a slope without tiles of its own below it.</summary>
    public void Detach(uint slope)
    {
        var wangId = (int[])Set(true)!.Tiles[slope].Clone();
        if (wangId[WangSet.Bottom] <= 1) return;
        wangId[WangSet.Bottom] = new SlopeTile(TileShape.Of(File.Tiles[slope])!, File.TileWidth, File.TileHeight).Solid[WangSet.Bottom] ? 1 : 0;
        Place(slope, slopes: true, wangId);
    }

    uint[] SlopesOver(int color) => [.. Set(true)!.Tiles.Where(t => t.Value[WangSet.Bottom] == color && color > 1).Select(t => t.Key)];

    public bool Remove(uint id) => RemoveFrom(id, false) | RemoveFrom(id, true);

    bool RemoveFrom(uint id, bool slopes)
    {
        if (Set(slopes)?.TileElement(id) is not { } tile) return false;
        Apply(editor => editor.Remove(tile));
        return true;
    }

    void Place(uint id, bool slopes, int[] wangId)
    {
        RemoveFrom(id, !slopes);
        if (Set(slopes) == null) AddSet(slopes ? WangSet.SlopesOf(terrain) : terrain);
        var set = Set(slopes)!;
        if (!set.HasRoles)
            throw new CliError($"terrain set {Text.Quote(set.Name)} was made in Tiled with {(set.Element["type"] != "mixed" ? $"the type {set.Element["type"]}" : $"{set.Colors.Length} terrains")}; roles are for sets of the type mixed with one terrain. Pick another --name");
        var text = string.Join(",", wangId);
        if (set.TileElement(id) is { } tile)
        {
            if (tile["wangid"] != text) Apply(editor => editor.SetAttribute(tile, "wangid", text, "tileid wangid"));
            return;
        }
        var next = set.Element.All("wangtile").FirstOrDefault(t => uint.Parse(t["tileid"]!) > id);
        Apply(editor =>
        {
            var element = $"{editor.ChildLead(set.Element)}<wangtile tileid=\"{id}\" wangid=\"{text}\"{editor.SelfClose}";
            if (next != null) editor.Replace(editor.LeadStart(next), editor.LeadStart(next), element);
            else editor.Append(set.Element, element);
        });
    }

    void AddSet(string name) => Apply(editor =>
    {
        var sets = File.Element.First("wangsets");
        var lead = sets == null ? editor.ChildLead(File.Element) : editor.Lead(sets);
        var (setLead, escaped) = (editor.Deeper(lead), XmlElement.EscapeAttribute(name));
        var color = Palette[(sets?.Children.Count ?? 0) % Palette.Length];
        var set = $"{setLead}<wangset name=\"{escaped}\" type=\"mixed\" tile=\"-1\">{editor.Deeper(setLead)}{Color(editor, name.EndsWith(" slopes", StringComparison.Ordinal) ? XmlElement.EscapeAttribute(terrain) : escaped, color)}{setLead}</wangset>";
        if (sets == null) editor.Append(File.Element, $"{lead}<wangsets>{set}{lead}</wangsets>");
        else editor.Append(sets, set);
    });

    void AddColor(WangSet set, string name, int number) => Apply(editor =>
    {
        var last = set.Element.All("wangcolor").Last();
        editor.Replace(last.End, last.End, editor.Lead(last) + Color(editor, name, Palette[number % Palette.Length]));
    });

    static string Color(TextEditor editor, string escapedName, string color) => $"<wangcolor name=\"{escapedName}\" color=\"{color}\" tile=\"-1\" probability=\"1\"{editor.SelfClose}";

    void Apply(Action<TsxEditor> edit)
    {
        var editor = new TsxEditor(File);
        edit(editor);
        File = new(File.File, editor.Apply());
    }

    public void Save(string path) => new TsxEditor(File).Save(path);
}
