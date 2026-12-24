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
                var line = $"  {Text.Quote(layer.Name)} cells={layer.Gids.Count(g => g != 0)}";
                if (!layer.Visible) line += " hidden";
                if (element["locked"] == "1") line += " locked";
                foreach (var name in Notable)
                    if (element[name] is { Length: > 0 } value && !value.Equals("#ffffff", StringComparison.OrdinalIgnoreCase)) line += $" {name}={value}";
                output.Add(line);
            }
            else if (element.Name == "objectgroup")
                output.Add($"  {Text.Quote(element["name"] ?? "")} objects={element.All("object").Count()}{(element["visible"] == "0" ? " hidden" : "")} (object group)");
            else continue;
            AddProperties(element, "    ");
        }
        return string.Join("\n", output);

        void AddProperties(XmlElement owner, string indent)
        {
            foreach (var p in owner.First("properties")?.All("property") ?? [])
            {
                var value = p["value"] ?? XmlElement.Unescape(map.Source[p.ContentStart..p.ContentEnd]);
                output.Add($"{indent}{p["name"]} = {value}{(p["type"] is { Length: > 0 } type ? $" ({type})" : "")}");
            }
        }
    }
}
