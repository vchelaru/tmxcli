namespace TmxCli.Commands;

static class LayerCommand
{
    static readonly string[] Verbs = ["add", "rename", "move", "remove", "show", "hide"];

    public static string Run(string[] argv)
    {
        var args = new Arguments("layer", argv, 2, string.Join(" ", Verbs) + " name above below");
        var map = new TmxMap(args.Positional[0]);
        var verb = args.OneOf(Verbs);
        var name = args.Get(verb)!;
        var placed = args.Has("above") || args.Has("below");
        if (placed && verb is not ("add" or "move")) throw new CliError($"--above and --below don't apply to --{verb}");
        if (args.Has("name") != (verb == "rename")) throw new CliError(verb == "rename" ? "--rename needs --name <new>" : $"--name doesn't apply to --{verb}");

        var editor = new MapEditor(map);
        if (verb == "add") Add(editor, map, name, placed ? Target(args, map).At : null);
        else
        {
            var layer = map.FindLayer(name);
            var element = layer.Element;
            var start = LineStart(map, element);
            switch (verb)
            {
                case "rename":
                    editor.SetAttribute(element, "name", FreeName(map, args.Get("name")!), addAfter: "id");
                    break;
                case "remove":
                    editor.Replace(start, element.End, "");
                    break;
                case "move":
                    var (target, at) = Target(args, map);
                    if (target == layer) throw new CliError("a layer can't be moved relative to itself");
                    if (at == start || at == element.End) break;
                    editor.Replace(at, at, map.Source[start..element.End]);
                    editor.Replace(start, element.End, "");
                    break;
                case "hide" when layer.Visible:
                    editor.SetAttribute(element, "visible", "0", addAfter: "height");
                    break;
                case "show" when !layer.Visible:
                    editor.RemoveAttribute(element, "visible");
                    break;
            }
        }
        editor.Save(args.Positional[1]);
        return $"{verb} {Text.Quote(name)}: {(editor.HasEdits ? "done" : "already so, nothing changed")}";
    }

    static void Add(MapEditor editor, TmxMap map, string name, int? at)
    {
        FreeName(map, name);
        if (map.Layers.Length == 0) throw new CliError($"{map.File} has no tile layer to add to");
        var insertAt = at ?? map.Layers[^1].Element.End;
        // Ids in the repo's maps aren't always below nextlayerid, so check them too.
        var id = map.Element.Children.Where(c => c.Name is "layer" or "objectgroup").Select(c => int.Parse(c["id"] ?? "0") + 1)
            .Append(int.Parse(map.Element["nextlayerid"] ?? "1")).Max();
        var newLine = map.Source.Contains("\r\n") ? "\r\n" : "\n";
        editor.SetAttribute(map.Element, "nextlayerid", $"{id + 1}", addAfter: "infinite");
        editor.Replace(insertAt, insertAt, string.Join(newLine,
            "",
            $" <layer id=\"{id}\" name=\"{XmlElement.EscapeAttribute(name)}\" width=\"{map.Width}\" height=\"{map.Height}\">",
            "  <data encoding=\"base64\" compression=\"gzip\">",
            "   " + MapEditor.Encode(new uint[map.Width * map.Height]),
            "  </data>",
            " </layer>"));
    }

    static string FreeName(TmxMap map, string name)
    {
        if (name == "") throw new CliError("a layer needs a name");
        if (map.Layers.Any(l => l.Name == name)) throw new CliError($"{map.File} already has a layer named {Text.Quote(name)}");
        return name;
    }

    /// <summary>Where the whitespace before an element starts, so that moving or removing it takes its line along.</summary>
    static int LineStart(TmxMap map, XmlElement element)
    {
        var i = element.Start;
        while (char.IsWhiteSpace(map.Source[i - 1])) i--;
        return i;
    }

    static (Layer Layer, int At) Target(Arguments args, TmxMap map)
    {
        var side = args.OneOf("above", "below");
        var layer = map.FindLayer(args.Get(side)!);
        return (layer, side == "above" ? layer.Element.End : LineStart(map, layer.Element));
    }
}
