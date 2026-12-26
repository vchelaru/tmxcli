namespace TmxCli.Commands;

static class ObjectsCommand
{
    public static string Run(string[] argv)
    {
        var args = new Arguments("objects", argv, 1, "group");
        var map = new TmxMap(args.Positional[0]);
        var groups = args.Get("group") is { } name ? [map.FindGroup(name)] : map.Groups.ToArray();
        if (groups.Length == 0) return "no object groups";
        var output = new List<string>();
        foreach (var group in groups)
        {
            var objects = map.Objects.Where(o => o.Group == group).ToArray();
            output.Add($"{Text.Quote(group["name"] ?? "")} {objects.Length} objects");
            foreach (var o in objects)
            {
                output.Add("  " + o.Describe(map));
                output.AddRange(Properties.Describe(map.Source, o.Element, "    "));
            }
        }
        return string.Join("\n", output);
    }
}
