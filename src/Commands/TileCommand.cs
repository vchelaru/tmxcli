namespace TmxCli.Commands;

static class TileCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("tile", argv, 2, "id box type probability shape polygon " + Properties.Options);
        var file = new TsxFile(args.Positional[0]);
        if (!args.Has("id") && !args.Has("box")) throw new CliError("--id or --box is required");
        var ids = file.ParseIds(args);
        var type = args.Get("type");
        var probability = args.Get("probability") is { } p ? Num.TryParse(p) is >= 0 and var number ? number : throw new CliError($"--probability takes a number of 0 or more: {p}") : (double?)null;
        var properties = new Properties.Changes(args);
        if (args.Has("shape") && args.Has("polygon")) throw new CliError("give --shape or --polygon, not both");
        var notes = new List<string>();
        var shapes = Shapes();
        if (type == null && probability == null && !properties.Any && !args.Has("shape") && !args.Has("polygon")) throw new CliError("give --type, --shape, --polygon, --probability, --prop or --remove-prop");
        if (properties.Names.FirstOrDefault(n => n is "Name" or "ParentId") is { } reserved)
            throw new CliError($"aecli keeps a tile animation's name and its group of tiles in the property {reserved}; change animations with aecli");

        var editor = new TsxEditor(file);
        foreach (var id in ids)
            if (file.Tiles.TryGetValue(id, out var tile)) Change(tile);
            else Add(id);
        editor.Save(args.Positional[1]);
        return $"{ids.Length} tiles: {(editor.HasEdits ? "done" : "already so, nothing changed")}" + string.Concat(notes.Select(n => "\n" + n));

        // Tiles that keep the shape they have aren't in it; null is for none.
        Dictionary<uint, TileShape?> Shapes()
        {
            var (width, height) = (file.TileWidth, file.TileHeight);
            if (args.Get("polygon") is { } polygon)
            {
                var points = TileShape.ParsePolygon(polygon);
                if (args.GetAll("box") is not (null or [_]) || args.Has("box") == args.Has("id")) throw new CliError("--polygon needs one --box, which it is drawn over, or --id");
                var box = args.Get("box") is { } b ? file.ParseBox(b) : new CellBox(0, 0, 1, 1);
                if (points.Min(p => p.X) < 0 || points.Min(p => p.Y) < 0 || points.Max(p => p.X) > box.Width * width || points.Max(p => p.Y) > box.Height * height)
                    throw new CliError($"--polygon goes outside the box, which is {box.Width * width}x{box.Height * height} pixels");
                var result = ids.ToDictionary(id => id, id => args.Has("id") ? TileShape.Clip(points, 0, 0, width, height)
                    : TileShape.Clip(points, ((int)id % file.Columns - box.Left) * width, ((int)id / file.Columns - box.Top) * height, width, height));
                notes.AddRange(result.Select(r => $"{r.Key} {r.Value?.Describe(width, height) ?? "outside the polygon, no shape"}"));
                return result;
            }
            if (args.Get("shape") is not { } shape) return [];
            if (shape == "none") return ids.ToDictionary(id => id, _ => (TileShape?)null);
            if (shape != "auto") return ids.ToDictionary(id => id, _ => (TileShape?)TileShape.Named(shape, width, height));

            var art = new TilesetArt(file);
            var suggested = new Dictionary<uint, TileShape?>();
            foreach (var id in ids)
            {
                var (fit, match) = TileShape.Suggest(art, id);
                if (fit == null) { notes.Add($"{id} empty, left as it was"); continue; }
                if (match < TileShape.Fits) { notes.Add($"{id} NO SUGGESTION: the closest simple shape, {fit.Describe(width, height)}, matches only {match * 100:0}% of the art; left as it was"); continue; }
                suggested[id] = fit;
                notes.Add($"{id} {fit.Describe(width, height)}{(match < TileShape.Sure ? " CHECK" : "")} ({match * 100:0}% of the art)");
            }
            notes.Insert(0, "The shapes are suggestions from the visible pixels, which can't tell a slope drawn in front of more ground. Look at \"tmxcli tileset --picture\" and correct one with --shape or --polygon");
            return suggested;
        }

        void Change(XmlElement tile)
        {
            var id = uint.Parse(tile["id"]!);
            var group = tile.First("objectgroup");
            // A shape that is there already isn't written again, however it is laid out.
            var changesShape = shapes.TryGetValue(id, out var shape) && (shape == null ? group != null : TileShape.Of(tile)?.IsSameAs(shape) != true);
            var typeAttribute = tile["type"] != null || tile["class"] == null && file.TypeAttribute == "type" ? "type" : "class";
            var clearsType = type == "" && tile[typeAttribute] != null;
            var clearsProbability = probability == 1 && tile["probability"] != null;
            var isNew = tile.Children.Count == 0;
            var emptied = new List<XmlElement>();
            if (!isNew && properties.Apply(editor, file.Source, tile) is { } emptyProperties) emptied.Add(emptyProperties);
            if (changesShape && shape == null) emptied.Add(group!);

            // What goes in a tile that has no children, or whose children all go.
            var lead = isNew ? editor.Deeper(editor.Lead(tile)) : editor.ChildLead(tile);
            var added = (isNew ? properties.Render(editor, lead) : "") + (changesShape && shape != null && group == null ? lead + shape.Render(editor, lead) : "");
            // A tile left with nothing but its id goes, as Tiled leaves it out.
            var attributesLeft = tile.AttributeCount - 1 - (clearsType ? 1 : 0) - (clearsProbability ? 1 : 0);
            if ((emptied.Count > 0 || clearsType || clearsProbability) && attributesLeft == 0 && string.IsNullOrEmpty(type) && probability is (null or 1)
                && !properties.Sets && added == "" && tile.Children.All(emptied.Contains))
            {
                editor.Remove(tile);
                return;
            }
            if (added != "" && isNew) editor.Append(tile, added);
            else if (added != "" && emptied.Count == tile.Children.Count) editor.Replace(tile.ContentStart, tile.ContentEnd, added + editor.Lead(tile));
            else
            {
                if (added != "" && tile.First("animation") is { } animation) editor.Replace(editor.LeadStart(animation), editor.LeadStart(animation), added);
                else if (added != "") editor.Append(tile, added);
                if (changesShape && shape != null && group != null) editor.Replace(group.Start, group.End, shape.Render(editor, lead));
                // Children that come back make emptying them a plain removal.
                if (properties.Sets && tile.First("properties") == null) foreach (var child in emptied) editor.Remove(child);
                else if (emptied.Count > 0) editor.RemoveChildren(tile, emptied);
            }
            if (type != null) editor.SetOrRemoveAttribute(tile, typeAttribute, type == "" ? null : type, TsxEditor.TileOrder);
            if (probability is { } value)
                editor.SetOrRemoveAttribute(tile, "probability", value == 1 ? null : Num.Format(value), TsxEditor.TileOrder);
        }

        void Add(uint id)
        {
            var attributes = "";
            var shape = shapes.GetValueOrDefault(id);
            if (!string.IsNullOrEmpty(type)) attributes += $" {file.TypeAttribute}=\"{XmlElement.EscapeAttribute(type)}\"";
            if (probability is not (null or 1)) attributes += $" probability=\"{Num.Format(probability.Value)}\"";
            if (attributes == "" && !properties.Sets && shape == null) return;
            editor.AddTile(id, lead =>
            {
                var inner = editor.Deeper(lead);
                var children = properties.Render(editor, inner) + (shape == null ? "" : inner + shape.Render(editor, inner));
                return $"<tile id=\"{id}\"{attributes}{(children == "" ? editor.SelfClose : $">{children}{lead}</tile>")}";
            });
        }
    }
}
