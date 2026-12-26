using System.IO.Compression;
using System.Runtime.InteropServices;

namespace TmxCli;

class MapEditor(TmxMap map) : TextEditor(map.Source, map.Element)
{
    // Attribute orders as Tiled writes them.
    public const string MapOrder = "version tiledversion class orientation renderorder compressionlevel width height tilewidth tileheight infinite " +
        "hexsidelength staggeraxis staggerindex parallaxoriginx parallaxoriginy backgroundcolor nextlayerid nextobjectid";
    public const string LayerOrder = "color draworder id name class x y width height visible locked opacity tintcolor offsetx offsety parallaxx parallaxy";
    public const string ObjectOrder = "id template name type class gid x y width height rotation visible";

    /// <summary>Replaces a layer's cells. Its data text is left alone when nothing changes.</summary>
    /// <returns>How many cells changed.</returns>
    public int SetCells(Layer layer, uint[] gids)
    {
        var changed = gids.Where((g, i) => g != layer.Gids[i]).Count();
        if (changed > 0 && layer.IsCsv)
        {
            // Only the changed cells' own text, so the other rows stay as they are however they are laid out.
            var spans = Csv.CellSpans(map.Source, layer.Element.First("data")!);
            for (var i = 0; i < gids.Length; i++)
                if (gids[i] != layer.Gids[i]) Replace(spans[i].Start, spans[i].End, $"{gids[i]}");
        }
        else if (changed > 0) WriteCells(layer, gids, map.Width);
        return changed;
    }

    /// <summary>Replaces the cells of several layers, by name.</summary>
    /// <returns>What to print: the layers that changed.</returns>
    public string SetCells(IEnumerable<KeyValuePair<string, uint[]>> layers) => Changes(layers.Select(l => (Text.Quote(l.Key), SetCells(map.FindLayer(l.Key), l.Value))));

    /// <summary>"Ground: 3 cells changed" for each layer that did.</summary>
    public static string Changes(IEnumerable<(string Layer, int Count)> changes) =>
        string.Join("\n", changes.ToArray().Where(c => c.Count > 0).Select(c => $"{c.Layer}: {c.Count} cells changed").DefaultIfEmpty("no cells changed"));

    /// <summary>Writes all of a layer's cells in the format it has.</summary>
    public void WriteCells(Layer layer, uint[] gids, int width)
    {
        var data = layer.Element.First("data")!;
        var old = map.Source[data.ContentStart..data.TextEnd];
        var cells = old.Trim();
        var start = data.ContentStart + old.IndexOf(cells, StringComparison.Ordinal);
        Replace(start, start + cells.Length, layer.IsCsv ? Csv.Encode(gids, width, Csv.LineBreakOf(old) ?? LineBreak) : Encode(gids));
        // Some FlatRedBall tools write the number of cells after the data.
        if (data.First("length") is { } length && gids.Length != layer.Gids.Length) Replace(length.ContentStart, length.ContentEnd, $"{gids.Length}");
    }

    /// <summary>Moves an object by whole pixels.</summary>
    public void MoveObject(MapObject o, int x, int y)
    {
        if (x != 0) SetAttribute(o.Element, "x", Moved(o.X, x), ObjectOrder);
        if (y != 0) SetAttribute(o.Element, "y", Moved(o.Y, y), ObjectOrder);
    }

    // Rounded so that adding doesn't turn 228.667 into 260.66700000000003.
    static string Moved(double from, double by) => Num.Format(Math.Round(from + by, 9));

    /// <summary>The file's line break.</summary>
    public string LineBreak => Csv.LineBreakOf(map.Source) ?? "\n";

    /// <summary>Takes an id for a new layer or object and moves the map's counter past it.</summary>
    /// <param name="counter">"nextlayerid" or "nextobjectid".</param>
    /// <param name="users">The elements that already have such an id.</param>
    public int TakeId(string counter, IEnumerable<XmlElement> users)
    {
        // Ids in a map aren't always below the counter, so check them too.
        var id = users.Select(e => int.Parse(e["id"] ?? "0") + 1).Append(int.Parse(map.Element[counter] ?? "1")).Max();
        SetAttribute(map.Element, counter, $"{id + 1}", MapOrder);
        return id;
    }

    /// <summary>Adds copies of objects, which can be from another map, moved by pixels. They get new ids and no name, since a name can be used once.</summary>
    /// <param name="group">The group they go in, or null for the one of the same name.</param>
    /// <returns>The new ids.</returns>
    public int[] CopyObjects(TmxMap source, MapObject[] objects, double x, double y, XmlElement? group = null)
    {
        if (objects.Length == 0) return [];
        var first = map.Objects.Select(o => o.Id + 1).Append(int.Parse(map.Element["nextobjectid"] ?? "1")).Max();
        SetAttribute(map.Element, "nextobjectid", $"{first + objects.Length}", MapOrder);
        foreach (var copies in objects.Select((o, i) => (Object: o, Id: first + i)).GroupBy(o => group ?? map.FindGroup(o.Object.Group["name"] ?? "")))
            Append(copies.Key, string.Concat(copies.Select(c => ChildLead(copies.Key) + TextOf(c.Object, c.Id))));
        return [.. Enumerable.Range(first, objects.Length)];

        string TextOf(MapObject o, int id)
        {
            var text = source.Source[o.Element.Start..o.Element.End];
            var element = XmlElement.Parse(text, source.File);
            var copy = new TextEditor(text, element);
            copy.SetAttribute(element, "id", $"{id}", ObjectOrder);
            copy.SetOrRemoveAttribute(element, "name", null, ObjectOrder);
            if (x != 0) copy.SetAttribute(element, "x", Moved(o.X, x), ObjectOrder);
            if (y != 0) copy.SetAttribute(element, "y", Moved(o.Y, y), ObjectOrder);
            if (source != map && element["gid"] is { } gid) copy.SetAttribute(element, "gid", $"{map.Convert(source, uint.Parse(gid))}", ObjectOrder);
            return copy.Apply();
        }
    }

    public static string Encode(uint[] gids)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal)) gzip.Write(MemoryMarshal.AsBytes<uint>(gids));
        return Convert.ToBase64String(output.ToArray());
    }

    public void CheckOutput(string path) => CheckOutput(path, map.File, ".tmx", "tileset", map.Tilesets.Select(t => t.RelativePath).OfType<string>());

    /// <summary>Refuses an output folder from which a tileset that was just added wouldn't resolve.</summary>
    public void CheckTilesets(string original) => CheckOutput(map.File, original, ".tmx", "tileset", map.Tilesets.Select(t => t.RelativePath).OfType<string>());

    public void Save(string path)
    {
        CheckOutput(path);
        Write(path);
    }
}
