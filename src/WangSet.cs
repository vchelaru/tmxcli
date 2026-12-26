namespace TmxCli;

/// <summary>A terrain set of a tileset, which Tiled stores as a wangset.</summary>
/// <remarks>
/// A terrain that this tool writes is two sets. The one with the terrain's name has the flat tiles, one color, and a wangid per role.
/// The one named "&lt;terrain&gt; slopes" is apart so that Tiled's terrain brush doesn't take a slope for a corner. A slope's wangid says
/// which sides and corners of its cell are solid all along, by its collision shape. A tile that belongs under a slope has a color of its
/// own on its top side, and the slope has the same color on its bottom side.
/// Where the tileset allows mirrored tiles, which Tiled stores as its transformations, a mirrored tile has the mirrored wangid, as in Tiled.
/// A tile that goes under some slopes mirrored has its color on one of the top corners too, and each slope on the bottom corner it meets.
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
    /// <summary>The ways in which the tileset allows its tiles to be mirrored, the plain one first.</summary>
    public uint[] Flips { get; }

    /// <summary>"corner", "edge" or "mixed".</summary>
    public string Type => Element["type"] ?? "mixed";

    /// <summary>Whether it holds a terrain's slopes. A set that was made in Tiled can have such a name too.</summary>
    public bool IsSlopes { get; }
    public string Terrain => IsSlopes ? Name[..^Suffix.Length] : Name;

    /// <summary>Whether "tmxcli terrain" can give its tiles roles.</summary>
    public bool TakesRoles => IsSlopes || (Type == "mixed" && Colors.Length == 1);

    /// <summary>Whether its tiles have roles. Those of other sets made in Tiled have only colors.</summary>
    public bool HasRoles { get; }

    /// <summary>What messages call each color, and what --color takes: its name, or its number when it has no name of its own.</summary>
    public string[] ColorNames => [.. Colors.Select((c, i) => c == "" || Colors.Count(other => other == c) > 1 ? $"{i + 1}" : Text.Quote(c))];

    WangSet(XmlElement element, string file, uint flips)
    {
        Element = element;
        Flips = [.. Gid.Mirrored.Where(f => (f & ~flips) == 0)];
        Name = element["name"] ?? "";
        Colors = [.. element.All("wangcolor").Select(c => c["name"] ?? "")];
        foreach (var tile in element.All("wangtile"))
        {
            var id = (tile["wangid"] ?? "").Split(',').Select(n => int.TryParse(n, out var color) ? color : -1).ToArray();
            if (id.Length != 8 || id.Any(c => c < 0)) throw new CliError($"{file}: terrain set {Text.Quote(Name)} is in the format of Tiled 1.4 or older; save the tileset in a newer Tiled first");
            Tiles[uint.Parse(tile["tileid"]!)] = id;
        }
        // "tmxcli terrain" names the first color after the terrain and the others after slopes. If the first was renamed, a slope that is solid along a side tells.
        IsSlopes = Type == "mixed" && Name.EndsWith(Suffix, StringComparison.Ordinal) && Colors.Skip(1).All(c => c.StartsWith("under ", StringComparison.Ordinal))
            && (Colors.FirstOrDefault() == Name[..^Suffix.Length] || Tiles.Count == 0 || Tiles.Values.Any(w => w[0] + w[2] + w[4] + w[6] > 0));
        HasRoles = TakesRoles && (IsSlopes || Tiles.Count == 0 || Tiles.Values.Any(w => TerrainRole.Of(w, 1) != null));
    }

    public static WangSet[] AllOf(TsxFile file) => AllOf(file.Element, file.File);

    public static WangSet[] AllOf(XmlElement tileset, string file) => [.. (tileset.First("wangsets")?.All("wangset") ?? []).Select(s => new WangSet(s, file, FlipsOf(tileset)))];

    /// <summary>How a tileset allows its tiles to be mirrored.</summary>
    public static uint FlipsOf(XmlElement tileset) => tileset.First("transformations") is not { } allowed ? 0 : (allowed["hflip"] == "1" ? Gid.H : 0) | (allowed["vflip"] == "1" ? Gid.V : 0);

    /// <summary>The wangid of the mirrored or turned tile. The diagonal flip comes before the other two, as in Tiled.</summary>
    public static int[] Flip(int[] wangId, uint flips) => [.. Enumerable.Range(0, 8).Select(i =>
    {
        if ((flips & Gid.H) != 0) i = (8 - i) % 8;
        if ((flips & Gid.V) != 0) i = (12 - i) % 8;
        if ((flips & Gid.D) != 0) i = (14 - i) % 8;
        return wangId[i];
    })];

    /// <summary>Whether a tile of a set of slopes goes below them. One that does so upside down has its color at the bottom, as a slope has, but is solid on all sides.</summary>
    public static bool IsUnder(int[] wangId) => wangId[Top] > 1 || (wangId[Bottom] > 1 && wangId[Top] == 1 && wangId[2] == 1 && wangId[6] == 1);

    public IEnumerable<uint> Slopes => Tiles.Where(t => !IsUnder(t.Value)).Select(t => t.Key);

    /// <summary>The tiles that go below slopes, with those slopes. One that does so mirrored has the flips on its id.</summary>
    public Dictionary<uint, uint[]> Under => !IsSlopes ? [] : Tiles.Where(t => IsUnder(t.Value)).SelectMany(t => Flips.Select(f => (Tile: t.Key | f, Slopes: Slopes.Where(s => Fits(Tiles[s], Flip(t.Value, f), f)).ToArray())))
        .Where(u => u.Slopes.Length > 0 || Gid.FlipsOf(u.Tile) == 0).ToDictionary(u => u.Tile, u => u.Slopes);

    static bool Fits(int[] slope, int[] tile, uint flips)
    {
        var color = slope[Bottom];
        if (color <= 1 || tile[Top] != color) return false;
        var isMarked = tile[1] == color || tile[7] == color;
        return isMarked ? (tile[1] == color) == (slope[3] == color) && (tile[7] == color) == (slope[5] == color) : (flips & Gid.H) == 0 && slope[3] != color && slope[5] != color;
    }

    public static string SlopesOf(string terrain) => terrain + Suffix;

    public XmlElement? TileElement(uint id) => Element.All("wangtile").FirstOrDefault(t => t["tileid"] == $"{id}");

    /// <summary>"top", "slope", "under 36", "under 36, /H under 40", or the wangid when it is none that a role has.</summary>
    public string Describe(uint id)
    {
        var wangId = Tiles[id];
        if (IsSlopes)
            return !IsUnder(wangId) ? "slope" : UsesOf(id) is { Length: > 0 } uses ? string.Join(", ", uses.Select(u => $"{(u.Flips == 0 ? "" : $"/{Gid.FlipLetters(u.Flips)} ")}under {string.Join(",", u.Slopes)}")) : "under ";
        return HasRoles && TerrainRole.Of(wangId, 1) is { } role ? $"{role}" : $"[{string.Join(",", wangId)}]";
    }

    /// <summary>The slopes that a tile goes under, by how it is mirrored there.</summary>
    public (uint Flips, uint[] Slopes)[] UsesOf(uint id) => [.. Under.Where(u => Gid.WithoutFlips(u.Key) == id && u.Value.Length > 0).Select(u => (Gid.FlipsOf(u.Key), u.Value))];
}

/// <summary>Changes the roles of a terrain's tiles, one at a time, each on the text that the one before left.</summary>
class TerrainEditor(TsxFile original, string terrain)
{
    static readonly string[] Palette = ["#ff0000", "#00ff00", "#0000ff", "#ff7700", "#00e9ff", "#ff00d8", "#ffff00", "#a000ff", "#00a090", "#807040"];

    public TsxFile File { get; private set; } = original;

    public WangSet? Set(bool slopes) => WangSet.AllOf(File).FirstOrDefault(s => s.IsSlopes == slopes && s.Terrain == terrain);

    public uint[] Slopes => [.. Set(true)?.Slopes ?? []];

    /// <summary>The tiles that go below slopes, with those slopes.</summary>
    public Dictionary<uint, uint[]> Under => Set(true)?.Under ?? [];

    /// <summary>How the tileset allows its tiles to be mirrored.</summary>
    public uint Flips => WangSet.FlipsOf(File.Element);

    public string? RoleOf(uint id) => new[] { Set(false), Set(true) }.OfType<WangSet>().FirstOrDefault(s => s.Tiles.ContainsKey(id))?.Describe(id);

    /// <summary>The role of a tile that can be mirrored.</summary>
    public string? RoleOfTile(uint tile) => Gid.FlipsOf(tile) is 0 && RoleOf(tile) is { } plain && !plain.StartsWith("under ", StringComparison.Ordinal) ? plain
        : Under.TryGetValue(tile, out var over) ? $"under {string.Join(",", over)}"
        : Set(false)?.Tiles.GetValueOrDefault(Gid.WithoutFlips(tile)) is { } wangId && TerrainRole.Of(wangId, 1) is { } role ? $"{role.Flip(Gid.FlipsOf(tile))}" : RoleOf(Gid.WithoutFlips(tile));

    /// <param name="tile">The tile, which can be mirrored. Then the plain one has the mirrored role, since Tiled stores no other for it.</param>
    public void Put(uint tile, TerrainRole role)
    {
        var (id, flips) = (Gid.WithoutFlips(tile), Gid.FlipsOf(tile));
        var own = role.Flip(flips);
        if (flips != 0 && RoleOf(id) is { } old && old != $"{own}")
            throw new CliError($"tile {Gid.TileText(tile)} can't be {role}, since {id} is {old}. In Tiled a mirrored tile has the mirrored role of the plain one, so {id} would have to be {own}");
        Place(id, slopes: false, own.WangId(1));
        Allow(flips);
    }

    /// <summary>Lets the tileset's tiles be mirrored. Tiled then takes a mirrored tile only where no plain one fits.</summary>
    void Allow(uint flips)
    {
        foreach (var (flip, name) in new[] { (Gid.H, "hflip"), (Gid.V, "vflip") })
        {
            if ((flips & flip) == 0) continue;
            var allowed = File.Element.First("transformations");
            if (allowed?[name] == "1") continue;
            Apply(editor =>
            {
                if (allowed != null) editor.SetAttribute(allowed, name, "1", "hflip vflip rotate preferuntransformed");
                else
                {
                    var next = File.Element.First("properties") ?? File.Element.First("image")!;
                    editor.Replace(editor.LeadStart(next), editor.LeadStart(next), $"{editor.Lead(next)}<transformations hflip=\"{(name == "hflip" ? 1 : 0)}\" vflip=\"{(name == "vflip" ? 1 : 0)}\" rotate=\"0\" preferuntransformed=\"1\"{editor.SelfClose}");
                }
            });
        }
    }

    /// <summary>Marks a tile as a slope. Its shape tells the solid sides.</summary>
    /// <param name="tile">The tile, which can be mirrored. The plain one is a slope then too.</param>
    public void PutSlope(uint tile)
    {
        var id = Gid.WithoutFlips(tile);
        var shape = TileShape.Of(File.Tiles.GetValueOrDefault(id));
        if (shape is not { IsSlope: true })
            throw new CliError($"tile {id} has no sloped collision shape, which tells how high the slope is at its sides; give it one first with \"tmxcli tile --id {id} --polygon\"");
        int[] wangId = [.. new SlopeTile(shape, File.TileWidth, File.TileHeight).Solid.Select(s => s ? 1 : 0)];
        if (Set(true)?.Tiles.GetValueOrDefault(id) is { } old && old[WangSet.Bottom] is > 1 and var under)
            foreach (var i in new[] { 3, WangSet.Bottom, 5 }) if (old[i] == under) wangId[i] = under;
        Place(id, slopes: true, wangId);
        Allow(Gid.FlipsOf(tile));
    }

    /// <summary>Marks a tile as the one that goes below these slopes, where their art reaches into the next cell.</summary>
    public void PutUnder(uint tile, uint[] slopes)
    {
        var (id, set) = (Gid.WithoutFlips(tile), Set(true));
        foreach (var slope in slopes)
            if (set?.Tiles.ContainsKey(slope) != true || WangSet.IsUnder(set.Tiles[slope])) throw new CliError($"tile {slope} isn't a slope of {Text.Quote(terrain)} yet; add --role {slope}=slope before --role {Gid.TileText(tile)}=under:{slope}");
        if (Gid.FlipsOf(tile) != 0 || IsMarked(slopes) || Under.Any(u => Gid.WithoutFlips(u.Key) == id && Gid.FlipsOf(u.Key) != 0)) { PutMirrored(tile, slopes); return; }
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
    void Detach(uint slope)
    {
        var wangId = (int[])Set(true)!.Tiles[slope].Clone();
        if (wangId[WangSet.Bottom] <= 1) return;
        var solid = SolidOf(slope);
        foreach (var i in new[] { 3, WangSet.Bottom, 5 }) wangId[i] = solid[i];
        Place(slope, slopes: true, wangId);
    }

    uint[] SlopesOver(int color) => [.. Set(true)!.Slopes.Where(s => Set(true)!.Tiles[s][WangSet.Bottom] == color && color > 1)];

    int[] SolidOf(uint slope) => [.. new SlopeTile(TileShape.Of(File.Tiles.GetValueOrDefault(slope))
        ?? throw new CliError($"slope {slope} has no plain collision shape any more, which tells its solid sides; give it one with \"tmxcli tile --id {slope} --polygon\", or take it out with --remove {slope}"), File.TileWidth, File.TileHeight).Solid.Select(s => s ? 1 : 0)];

    bool IsMarked(IEnumerable<uint> slopes) => slopes.Any(s => MarkOf(s) != 0);

    /// <summary>The bottom corner that tells how the tiles below a slope are mirrored, or 0.</summary>
    int MarkOf(uint slope) => Set(true)!.Tiles[slope] is var w && w[WangSet.Bottom] is > 1 and var color ? w[5] == color ? 5 : w[3] == color ? 3 : 0 : 0;

    /// <summary>As <see cref="PutUnder"/>, for a tile or slopes where a mirrored tile is in play. All of the slopes with one color get a mark.</summary>
    void PutMirrored(uint tile, uint[] slopes)
    {
        var (id, isMirrored, upsideDown) = (Gid.WithoutFlips(tile), (tile & Gid.H) != 0, tile & Gid.V);
        var under = Under;
        // The same tile can be under other slopes the other way around, which then share the color.
        var partner = under.GetValueOrDefault(tile ^ Gid.H, []).Except(slopes).ToArray();
        uint[] over = [.. slopes, .. partner];
        var others = under.Where(u => Gid.WithoutFlips(u.Key) != id && u.Value.Intersect(over).Any()).ToArray();
        // Each slope with other tiles below it has its mark, or is as if it had the left one.
        var marks = over.Where(s => partner.Contains(s) || others.Any(o => o.Value.Contains(s))).ToDictionary(s => s, s => MarkOf(s) is not 0 and var mark ? mark : 5);
        if (others.Any(o => o.Value.Except(over).Any()) || marks.Where(m => others.Any(o => o.Value.Contains(m.Key))).Select(m => Set(true)!.Tiles[m.Key][WangSet.Bottom]).Distinct().Count() > 1)
            throw new CliError($"tile {Gid.TileText(tile)} can't be under {string.Join(",", slopes)}: slopes that share a tile share all of them, and these have others: {string.Join("; ", others.Select(o => $"{Gid.TileText(o.Key)} under {string.Join(",", o.Value)}"))}. Give each of those slopes the same tiles, or take the others out with --remove first");
        // Whether the tile's own mark is at its left, as seen when it isn't mirrored.
        bool IsLeft(uint slope) => (marks[slope] == 5) != (partner.Contains(slope) ? !isMirrored : isMirrored);
        var sides = marks.Keys.Select(IsLeft).Distinct().ToArray();
        if (sides.Length > 1) throw new CliError($"tile {Gid.TileText(tile)} can't be under {string.Join(",", over)}, since the other tiles there are mirrored in another way");
        var isLeft = sides.Length == 0 || sides[0];

        Allow(Gid.FlipsOf(tile));
        foreach (var slope in under.GetValueOrDefault(tile, []).Except(slopes)) Detach(slope);
        var color = over.Select(s => Set(true)!.Tiles[s][WangSet.Bottom]).FirstOrDefault(c => c > 1 && !SlopesOver(c).Except(over).Any(), Set(true)!.Colors.Length + 1);
        if (color > Set(true)!.Colors.Length) AddColor(Set(true)!, $"under {over[0]}", color);
        foreach (var slope in over)
        {
            var wangId = (int[])Set(true)!.Tiles[slope].Clone();
            var solid = SolidOf(slope);
            var isAcross = partner.Contains(slope) ? !isMirrored : isMirrored;
            (wangId[3], wangId[WangSet.Bottom], wangId[5]) = (solid[3], color, solid[5]);
            wangId[isLeft != isAcross ? 5 : 3] = color;
            Place(slope, slopes: true, wangId);
        }
        foreach (var other in others.GroupBy(o => Gid.WithoutFlips(o.Key) | (o.Key & Gid.V)))
        {
            // As it goes under one of the slopes.
            var (key, first) = (other.First().Key, other.First().Value[0]);
            PlaceUnder(key, first, color);
        }
        PlaceUnder(tile, slopes[0], color);

        // Its top meets the bottom of the slope.
        void PlaceUnder(uint placed, uint slope, int with)
        {
            var above = Set(true)!.Tiles[slope];
            int[] own = Set(true)!.Tiles.GetValueOrDefault(Gid.WithoutFlips(placed)) is { } old && WangSet.IsUnder(old) ? old : [1, 1, 1, 1, 1, 1, 1, 1];
            var seen = WangSet.Flip(own, Gid.FlipsOf(placed));
            (seen[7], seen[0], seen[1]) = (above[5], with, above[3]);
            Place(Gid.WithoutFlips(placed), slopes: true, WangSet.Flip(seen, Gid.FlipsOf(placed)));
        }
    }

    public bool Remove(uint id) => RemoveFrom(id, false) | RemoveFrom(id, true);

    bool RemoveFrom(uint id, bool slopes)
    {
        if (Set(slopes)?.TileElement(id) is not { } tile) return false;
        Apply(editor => editor.Remove(tile));
        return true;
    }

    void Place(uint id, bool slopes, int[] wangId)
    {
        if (WangSet.AllOf(File).FirstOrDefault(s => s.Name == terrain ? !s.TakesRoles : s.Name == WangSet.SlopesOf(terrain) && !s.IsSlopes) is { } other)
            throw new CliError($"terrain set {Text.Quote(other.Name)} was made in Tiled with {(other.Type != "mixed" ? $"the type {other.Type}" : $"{other.Colors.Length} terrains")}; roles are for sets of the type mixed with one terrain. Pick another --name");
        RemoveFrom(id, !slopes);
        if (Set(slopes) == null) AddSet(slopes ? WangSet.SlopesOf(terrain) : terrain);
        var set = Set(slopes)!;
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
