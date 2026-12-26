namespace TmxCli.Commands;

static class MapTilesetCommand
{
    public static readonly EditCommand Command = new("map-tileset", "add remove swap", "", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        switch (args.OneOf("add", "remove", "swap"))
        {
            case "add":
                var added = new TsxFile(args.Get("add")!);
                return Add(map, editor, added) ? $"{Text.Quote(Path.GetFileNameWithoutExtension(added.File))} added, {added.Count} tiles" : throw new CliError($"{map.File} uses {added.File} already");
            case "remove":
                var tileset = map.FindTileset(args.Get("remove")!);
                if (TilesetNumbers.Uses(map, tileset, _ => true) is { Length: > 0 } uses)
                    throw new CliError($"{Text.Quote(tileset.Name)} is in use, so it can't be removed. Clear or repaint these first, or use --swap:\n{string.Join("\n", uses)}");
                // The numbers after it stay as they are, so no cell changes. Tiled closes the gap when it saves.
                editor.Remove(tileset.Element);
                return $"{Text.Quote(tileset.Name)} removed";
            default:
                return Swap(map, args.Get("swap")!, editor);
        }
    }

    /// <summary>Adds a tileset after the others.</summary>
    /// <returns>False when the map has it already.</returns>
    public static bool Add(TmxMap map, MapEditor editor, TsxFile tileset)
    {
        CheckTileSize(map, tileset);
        if (map.Tilesets.Any(t => t.IsFile(tileset.File))) return false;
        var firstGid = map.Tilesets.LastOrDefault() is { } last ? last.FirstGid + last.Details.Count : 1;
        var element = $"<tileset firstgid=\"{firstGid}\" source=\"{XmlElement.EscapeAttribute(RelativePath(map, tileset))}\"{editor.SelfClose}";
        if (map.Element.All("tileset").LastOrDefault() is { } previous) editor.Replace(previous.End, previous.End, editor.Lead(previous) + element);
        else if (map.Element.Children.FirstOrDefault(c => c.Name != "properties") is { } next) editor.Replace(editor.LeadStart(next), editor.LeadStart(next), editor.Lead(next) + element);
        else editor.Append(map.Element, editor.ChildLead(map.Element) + element);
        return true;
    }

    static string Swap(TmxMap map, string option, MapEditor editor)
    {
        var equals = option.IndexOf('=');
        if (equals < 1) throw new CliError($"expected --swap <tileset>=<new.tsx>: {option}");
        var (old, tileset) = (map.FindTileset(option[..equals]), new TsxFile(option[(equals + 1)..]));
        CheckTileSize(map, tileset);
        if (old.IsFile(tileset.File)) throw new CliError($"{Text.Quote(old.Name)} is {tileset.File} already");
        if (TilesetNumbers.Uses(map, old, id => id >= tileset.Count) is { Length: > 0 } uses)
            throw new CliError($"{tileset.File} has only tiles 0..{tileset.Count - 1}, and the map uses higher ones of {Text.Quote(old.Name)}:\n{string.Join("\n", uses)}");
        var there = map.Tilesets.FirstOrDefault(t => t.IsFile(tileset.File));
        var numbers = there != null
            ? new TilesetNumbers(map) { Removed = old, Move = (t, id) => (t == old ? there : t, id) }
            : new TilesetNumbers(map) { Sources = { [old] = RelativePath(map, tileset) }, CountOf = t => t == old ? tileset.Count : t.Details.Count };
        var result = numbers.Write(editor);
        return $"{Text.Quote(old.Name)} is now {Text.Quote(Path.GetFileNameWithoutExtension(tileset.File))}, with the same tile ids{(result == "" ? "" : "\n" + result)}";
    }

    static void CheckTileSize(TmxMap map, TsxFile tileset)
    {
        if ((tileset.TileWidth, tileset.TileHeight) != (map.TileWidth, map.TileHeight))
            throw new CliError($"{tileset.File} has {tileset.TileWidth}x{tileset.TileHeight} tiles but the map grid is {map.TileWidth}x{map.TileHeight}");
    }

    static string RelativePath(TmxMap map, TsxFile tileset) => Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(map.File))!, Path.GetFullPath(tileset.File)).Replace('\\', '/');
}
