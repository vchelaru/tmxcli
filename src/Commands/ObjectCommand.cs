namespace TmxCli.Commands;

static class ObjectCommand
{
    static readonly string[] Shapes = ["rectangle", "point", "polygon", "polyline"];
    const string Fields = "at size points name type " + Properties.Options;

    public static string Run(string[] argv)
    {
        var args = new Arguments("object", argv, 2, "add set remove group " + Fields);
        var map = new TmxMap(args.Positional[0]);
        var verb = args.OneOf("add", "set", "remove");
        var fields = Fields.Split(' ').Where(args.Has).ToArray();
        if (args.Has("group") != (verb == "add")) throw new CliError(verb == "add" ? "--add needs --group <name>" : $"--group doesn't apply to --{verb}");
        if (verb == "remove" && fields.Length > 0) throw new CliError($"--{fields[0]} doesn't apply to --remove");
        if (verb == "set" && fields.Length == 0) throw new CliError("--set needs something to change, such as --at");

        var editor = new MapEditor(map);
        int id;
        if (verb == "add") id = Add(editor, map, args);
        else
        {
            var o = map.FindObject(args.Get(verb)!);
            id = o.Id;
            if (verb == "remove") editor.RemoveChildren(o.Group, [o.Element]);
            else Set(editor, map, o, args);
        }
        editor.Save(args.Positional[1]);
        return $"{verb} object {id}: {(editor.HasEdits ? "done" : "already so, nothing changed")}";
    }

    static int Add(MapEditor editor, TmxMap map, Arguments args)
    {
        var shape = args.Get("add")!;
        if (!Shapes.Contains(shape)) throw new CliError($"--add takes one of {string.Join(", ", Shapes)}: {shape}");
        if (args.Has("size") && shape != "rectangle") throw new CliError($"--size doesn't apply to a {shape}");
        if (args.Has("points") != (shape is "polygon" or "polyline")) throw new CliError(args.Has("points") ? $"--points doesn't apply to a {shape}" : $"a {shape} needs --points");
        if (args.Has("remove-prop")) throw new CliError("--remove-prop doesn't apply to --add");
        var group = map.FindGroup(args.Get("group")!);
        var (x, y) = Num.ParsePair(args.Require("at"));
        var id = editor.TakeId("nextobjectid", map.Objects.Select(o => o.Element));

        var tag = $"<object id=\"{id}\"";
        AddAttribute("name", args.Get("name"));
        AddAttribute(map.TypeAttribute, args.Get("type"));
        tag += $" x=\"{Num.Format(x)}\" y=\"{Num.Format(y)}\"";
        if (args.Get("size") is { } size)
        {
            var (width, height) = ParseSize(size);
            AddAttribute("width", width);
            AddAttribute("height", height);
        }
        var lead = editor.ChildLead(group);
        var inner = editor.Deeper(lead);
        var children = new Properties.Changes(args).Render(editor, inner);
        if (args.Get("points") is { } points) children += $"{inner}<{shape} points=\"{FormatPoints(shape, points)}\"{editor.SelfClose}";
        if (shape == "point") children += $"{inner}<point{editor.SelfClose}";
        editor.Append(group, lead + tag + (children == "" ? editor.SelfClose : $">{children}{lead}</object>"));
        return id;

        void AddAttribute(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value)) tag += $" {name}=\"{XmlElement.EscapeAttribute(value)}\"";
        }
    }

    static void Set(MapEditor editor, TmxMap map, MapObject o, Arguments args)
    {
        if (o.Shape == "template") throw new CliError($"object {o.Id} comes from a template; change it in Tiled");
        if (args.Has("points") && o.Points == null) throw new CliError($"object {o.Id} is a {o.Shape}, which has no points");
        if (args.Has("size") && o.Shape is ("point" or "polygon" or "polyline")) throw new CliError($"object {o.Id} is a {o.Shape}, which has no size");

        if (args.Get("name") is { } name) SetText("name", name);
        if (args.Get("type") is { } type) SetText(o.Element["type"] != null ? "type" : o.Element["class"] != null ? "class" : map.TypeAttribute, type);
        if (args.Get("at") is { } at)
        {
            var (x, y) = Num.ParsePair(at);
            SetText("x", Num.Format(x));
            SetText("y", Num.Format(y));
        }
        if (args.Get("size") is { } size)
        {
            var (width, height) = ParseSize(size);
            SetText("width", width);
            SetText("height", height);
        }
        if (args.Get("points") is { } points)
            editor.SetOrRemoveAttribute(o.Points!, "points", FormatPoints(o.Shape, points), "points");
        if (new Properties.Changes(args).Apply(editor, map.Source, o.Element) is { } emptied) editor.RemoveChildren(o.Element, [emptied]);

        // Tiled leaves an empty name or type and a zero size out.
        void SetText(string attribute, string value) =>
            editor.SetOrRemoveAttribute(o.Element, attribute, value == "" ? null : value, MapEditor.ObjectOrder);
    }

    /// <returns>Each "" when it is 0.</returns>
    static (string Width, string Height) ParseSize(string size)
    {
        var (width, height) = Num.ParsePair(size);
        if (width < 0 || height < 0) throw new CliError($"--size can't be negative: {size}");
        return (width == 0 ? "" : Num.Format(width), height == 0 ? "" : Num.Format(height));
    }

    static string FormatPoints(string shape, string points)
    {
        var parsed = MapObject.ParsePoints(points);
        var least = shape == "polygon" ? 3 : 2;
        if (parsed.Length < least) throw new CliError($"a {shape} needs at least {least} points, separated by spaces: {points}");
        return string.Join(" ", parsed.Select(p => $"{Num.Format(p.X)},{Num.Format(p.Y)}"));
    }
}
