namespace TmxCli;

/// <summary>A tile's number in the map belongs to the next tileset, because its own has grown since the map was made.</summary>
class TilesetOverlapException(string message) : CliError(message);

/// <summary>
/// Gives a map's tilesets the numbers they need. A cell holds the tileset's firstgid plus the tile's id, so a tileset that grows reaches
/// into the numbers of the next one. Until the next one moves, Tiled and this tool read those numbers as the next one's tiles.
/// </summary>
class TilesetNumbers(TmxMap map)
{
    /// <summary>How many tiles a tileset has or will have.</summary>
    public Func<Tileset, uint> CountOf { get; init; } = t => t.Details.Count;
    /// <summary>Which tile takes a tile's place.</summary>
    public Func<Tileset, uint, (Tileset Tileset, uint Id)> Move { get; init; } = (t, id) => (t, id);
    /// <summary>The .tsx paths of tilesets that become another one.</summary>
    public Dictionary<Tileset, string> Sources { get; init; } = [];
    public Tileset? Removed { get; init; }

    /// <summary>Changes the firstgid of the tilesets that have to move, and the cells and objects with their tiles.</summary>
    /// <returns>What to print, or "" when nothing moved.</returns>
    public string Write(MapEditor editor)
    {
        var (first, end, moved) = (new Dictionary<Tileset, uint>(), 1u, new List<string>());
        foreach (var tileset in map.Tilesets.Where(t => t != Removed))
        {
            first[tileset] = Math.Max(tileset.FirstGid, end);
            // The last one's file isn't needed.
            if (tileset != map.Tilesets[^1]) end = first[tileset] + CountOf(tileset);
            var isMoved = first[tileset] != tileset.FirstGid;
            if (isMoved) moved.Add($"{Text.Quote(tileset.Name)} now starts at {first[tileset]}");
            var source = Sources.GetValueOrDefault(tileset);
            if (source != null && tileset.Source == null)
                editor.Replace(tileset.Element.Start, tileset.Element.End, $"<tileset firstgid=\"{first[tileset]}\" source=\"{XmlElement.EscapeAttribute(source)}\"{editor.SelfClose}");
            else
            {
                if (isMoved) editor.SetAttribute(tileset.Element, "firstgid", $"{first[tileset]}", "firstgid source");
                if (source != null) editor.SetAttribute(tileset.Element, "source", source, "firstgid source");
            }
        }
        if (Removed != null) editor.Remove(Removed.Element);

        var cells = map.Layers.Sum(l => editor.SetCells(l, [.. l.Gids.Select(NewGid)]));
        var objects = 0;
        foreach (var o in map.Objects)
        {
            if (o.Element["gid"] is not { } text || uint.Parse(text) is var gid && NewGid(gid) == gid) continue;
            editor.SetAttribute(o.Element, "gid", $"{NewGid(uint.Parse(text))}", MapEditor.ObjectOrder);
            objects++;
        }
        if (moved.Count + cells + objects == 0) return "";
        return $"{(moved.Count == 0 ? "" : $"renumbered: {string.Join(", ", moved)}; ")}{cells} cells and {objects} objects have new numbers";

        uint NewGid(uint gid)
        {
            if (gid == 0) return 0;
            var (tileset, id) = map.TileOf(gid);
            (tileset, id) = Move(tileset, id);
            return first[tileset] + id | Gid.FlipsOf(gid);
        }
    }

    /// <summary>Where tiles of a tileset are used, a line per layer and one for objects.</summary>
    public static string[] Uses(TmxMap map, Tileset tileset, Func<uint, bool> isWanted)
    {
        const int listed = 8;
        var output = new List<string>();
        foreach (var layer in map.Layers) Add(Text.Quote(layer.Name), "cells", [.. Enumerable.Range(0, layer.Gids.Length).Where(i => IsUse(layer.Gids[i])).Select(i => $"{i % map.Width},{i / map.Width}")]);
        Add("objects", "by id", [.. map.Objects.Where(o => o.Element["gid"] is { } gid && IsUse(uint.Parse(gid))).Select(o => $"{o.Id}")]);
        return [.. output];

        bool IsUse(uint gid) => gid != 0 && map.TileOf(gid) is var (t, id) && t == tileset && isWanted(id);

        void Add(string where, string what, string[] uses)
        {
            if (uses.Length > 0) output.Add($"  {where}: {uses.Length} {what}: {string.Join(" ", uses.Take(listed))}{(uses.Length > listed ? $" and {uses.Length - listed} more" : "")}");
        }
    }
}
