namespace TmxCli.Commands;

static class TileCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("tile", argv, 2, "id type probability " + Properties.Options);
        var file = new TsxFile(args.Positional[0]);
        var ids = (args.GetAll("id") ?? throw new CliError("--id is required")).Select(file.ParseId).Distinct().Order().ToArray();
        var type = args.Get("type");
        var probability = args.Get("probability") is { } p ? Num.TryParse(p) is >= 0 and var number ? number : throw new CliError($"--probability takes a number of 0 or more: {p}") : (double?)null;
        var properties = new Properties.Changes(args);
        if (type == null && probability == null && !properties.Any) throw new CliError("give --type, --probability, --prop or --remove-prop");
        if (properties.Names.FirstOrDefault(n => n is "Name" or "ParentId") is { } reserved)
            throw new CliError($"aecli keeps a tile animation's name and its group of tiles in the property {reserved}; change animations with aecli");

        var editor = new TsxEditor(file);
        foreach (var id in ids)
            if (file.Tiles.TryGetValue(id, out var tile)) Change(tile);
            else Add(id);
        editor.Save(args.Positional[1]);
        return $"{ids.Length} tiles: {(editor.HasEdits ? "done" : "already so, nothing changed")}";

        void Change(XmlElement tile)
        {
            var emptied = properties.Apply(editor, file.Source, tile);
            var typeAttribute = tile["type"] != null || tile["class"] == null && file.TypeAttribute == "type" ? "type" : "class";
            var clearsType = type == "" && tile[typeAttribute] != null;
            var clearsProbability = probability == 1 && tile["probability"] != null;
            // A tile left with nothing but its id goes, as Tiled leaves it out.
            var attributesLeft = tile.AttributeCount - 1 - (clearsType ? 1 : 0) - (clearsProbability ? 1 : 0);
            if ((emptied != null || clearsType || clearsProbability) && attributesLeft == 0 && string.IsNullOrEmpty(type) && probability is (null or 1)
                && !properties.Sets && tile.Children.All(c => c == emptied))
            {
                editor.Remove(tile);
                return;
            }
            if (emptied != null) editor.RemoveChildren(tile, [emptied]);
            if (type != null) editor.SetOrRemoveAttribute(tile, typeAttribute, type == "" ? null : type, TsxEditor.TileOrder);
            if (probability is { } value)
                editor.SetOrRemoveAttribute(tile, "probability", value == 1 ? null : Num.Format(value), TsxEditor.TileOrder);
        }

        void Add(uint id)
        {
            var attributes = "";
            if (!string.IsNullOrEmpty(type)) attributes += $" {file.TypeAttribute}=\"{XmlElement.EscapeAttribute(type)}\"";
            if (probability is not (null or 1)) attributes += $" probability=\"{Num.Format(probability.Value)}\"";
            if (attributes == "" && !properties.Sets) return;
            editor.AddTile(id, lead => $"<tile id=\"{id}\"{attributes}" + (properties.Sets
                ? $">{properties.Render(editor, editor.Deeper(lead))}{lead}</tile>"
                : editor.SelfClose));
        }
    }
}
