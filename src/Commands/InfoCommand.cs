namespace TmxCli.Commands;

static class InfoCommand
{
    static readonly string[] Notable = ["opacity", "tintcolor", "offsetx", "offsety", "parallaxx", "parallaxy"];

    public static string Run(string[] argv)
    {
        var map = new TmxMap(new Arguments("info", argv, 1).Positional[0]);
        var output = new List<string> { $"map {map.Width}x{map.Height} cells, {map.TileWidth}x{map.TileHeight} tiles" };
        AddProperties(map.Element, "  ");
        output.Add("tilesets");
        foreach (var t in map.Tilesets) output.Add($"  {Text.Quote(t.Name)} firstgid={t.FirstGid} tiles={t.Details.Count} {t.Source ?? "embedded"}");
        output.Add("layers (first is drawn first)");
        foreach (var element in map.Element.Children)
        {
            if (element.Name == "layer")
            {
                var layer = map.Layers.First(l => l.Element == element);
                output.Add($"  {Text.Quote(layer.Name)} cells={layer.Gids.Count(g => g != 0)}{Settings(element)}");
            }
            else if (element.Name == "objectgroup")
                output.Add($"  {Text.Quote(element["name"] ?? "")} objects={element.All("object").Count()}{Settings(element)} (object group)");
            else continue;
            AddProperties(element, "    ");
        }
        var duplicates = ObjectNames.Duplicates(map).Select(d => $"  {ObjectNames.Describe(d)}").ToArray();
        if (duplicates.Length > 0) output.AddRange(["duplicate object names; the game crashes when it loads this map", .. duplicates]);
        return string.Join("\n", output);

        static string Settings(XmlElement layer)
        {
            var line = layer["visible"] == "0" ? " hidden" : "";
            if (layer["locked"] == "1") line += " locked";
            foreach (var name in Notable)
                if (layer[name] is { Length: > 0 } value && !value.Equals("#ffffff", StringComparison.OrdinalIgnoreCase)) line += $" {name}={value}";
            return line;
        }

        void AddProperties(XmlElement owner, string indent) => output.AddRange(Properties.Describe(map.Source, owner, indent));
    }
}
