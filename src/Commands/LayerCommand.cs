namespace TmxCli.Commands;

static class LayerCommand
{
    static readonly string[] Verbs = ["add", "rename", "move", "remove", "show", "hide", "lock", "unlock", "set"];

    public static readonly EditCommand Command = new("layer", string.Join(" ", Verbs) + " name above below opacity tint parallax", "objects", Edit);

    static string Edit(TmxMap map, Arguments args, MapEditor editor)
    {
        var verb = args.OneOf(Verbs);
        var name = args.Get(verb)!;
        var placed = args.Has("above") || args.Has("below");
        if (placed && verb is not ("add" or "move")) throw new CliError($"--above and --below don't apply to --{verb}");
        if (args.Has("name") != (verb == "rename")) throw new CliError(verb == "rename" ? "--rename needs --name <new>" : $"--name doesn't apply to --{verb}");
        if (args.Has("objects") && verb != "add") throw new CliError($"--objects doesn't apply to --{verb}");
        var hasSettings = args.Has("opacity") || args.Has("tint") || args.Has("parallax");
        if (hasSettings != (verb == "set")) throw new CliError(verb == "set" ? "--set needs --opacity, --tint or --parallax" : $"--opacity, --tint and --parallax don't apply to --{verb}");

        if (verb == "add") Add(editor, map, name, args.Has("objects"), placed ? Target(args, map, editor).At : null);
        else
        {
            var element = map.FindAnyLayer(name);
            switch (verb)
            {
                case "rename":
                    editor.SetAttribute(element, "name", FreeName(map, args.Get("name")!), MapEditor.LayerOrder);
                    break;
                case "remove":
                    editor.Remove(element);
                    break;
                case "move":
                    var (target, at) = Target(args, map, editor);
                    if (target == element) throw new CliError("a layer can't be moved relative to itself");
                    var start = editor.LeadStart(element);
                    if (at == start || at == element.End) break;
                    editor.Replace(at, at, map.Source[start..element.End]);
                    editor.Remove(element);
                    break;
                case "show" or "hide":
                    Switch(editor, element, "visible", isDefault: "1", verb == "show");
                    break;
                case "lock" or "unlock":
                    Switch(editor, element, "locked", isDefault: "0", verb == "lock");
                    break;
                case "set":
                    Set(editor, element, args);
                    break;
            }
        }
        return $"{verb} {Text.Quote(name)}: {(editor.HasEdits ? "done" : "already so, nothing changed")}";
    }

    /// <summary>Sets a "1" or "0" attribute, which Tiled leaves out when it has its default.</summary>
    static void Switch(MapEditor editor, XmlElement layer, string attribute, string isDefault, bool on)
    {
        var value = on ? "1" : "0";
        editor.SetOrRemoveAttribute(layer, attribute, value == isDefault ? null : value, MapEditor.LayerOrder);
    }

    static void Set(MapEditor editor, XmlElement layer, Arguments args)
    {
        if (args.Get("opacity") is { } opacity)
            SetNumber("opacity", Num.TryParse(opacity) is >= 0 and <= 1 and var o ? o : throw new CliError($"--opacity takes a number from 0 to 1: {opacity}"));
        if (args.Get("tint") is { } tint)
        {
            if (tint != "none" && Tint.TryParse(tint) == null) throw new CliError($"--tint takes #rrggbb, #aarrggbb or none: {tint}");
            editor.SetOrRemoveAttribute(layer, "tintcolor", tint == "none" ? null : tint.ToLowerInvariant(), MapEditor.LayerOrder);
        }
        if (args.Get("parallax") is { } parallax)
        {
            var (x, y) = Num.ParsePair(parallax);
            SetNumber("parallaxx", x);
            SetNumber("parallaxy", y);
        }

        // The default of all three is 1, and Tiled leaves defaults out.
        void SetNumber(string name, double value) =>
            editor.SetOrRemoveAttribute(layer, name, value == 1 ? null : Num.Format(value), MapEditor.LayerOrder);
    }

    static void Add(MapEditor editor, TmxMap map, string name, bool objects, int? at)
    {
        FreeName(map, name);
        var siblings = objects ? map.AnyLayers : map.AnyLayers.Where(l => l.Name == "layer");
        var insertAt = at ?? (siblings.LastOrDefault() ?? map.Element.Children.LastOrDefault()
            ?? throw new CliError($"{map.File} is empty; add its first layer in Tiled")).End;
        var id = editor.TakeId("nextlayerid", map.AnyLayers);
        var lead = editor.ChildLead(map.Element);
        var inner = editor.Deeper(lead);
        var empty = new uint[map.Width * map.Height];
        // Tiled puts CSV rows, and the closing tag after them, at the start of the line.
        var data = map.Layers.LastOrDefault() is { IsCsv: true }
            ? $"<data encoding=\"csv\">{editor.LineBreak}{Csv.Encode(empty, map.Width, editor.LineBreak)}{editor.LineBreak}</data>"
            : $"<data encoding=\"base64\" compression=\"gzip\">{editor.Deeper(inner)}{MapEditor.Encode(empty)}{inner}</data>";
        var attributes = $"id=\"{id}\" name=\"{XmlElement.EscapeAttribute(name)}\"";
        editor.Replace(insertAt, insertAt, objects
            ? $"{lead}<objectgroup {attributes}{editor.SelfClose}"
            : $"{lead}<layer {attributes} width=\"{map.Width}\" height=\"{map.Height}\">" +
              $"{inner}{data}{lead}</layer>");
    }

    static string FreeName(TmxMap map, string name)
    {
        if (name == "") throw new CliError("a layer needs a name");
        if (map.AnyLayers.Any(l => l["name"] == name)) throw new CliError($"{map.File} already has a layer named {Text.Quote(name)}");
        return name;
    }

    static (XmlElement Layer, int At) Target(Arguments args, TmxMap map, MapEditor editor)
    {
        var side = args.OneOf("above", "below");
        var layer = map.FindAnyLayer(args.Get(side)!);
        return (layer, side == "above" ? layer.End : editor.LeadStart(layer));
    }
}
