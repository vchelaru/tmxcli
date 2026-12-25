namespace TmxCli;

/// <summary>Which layers a picture shows, written as "-Boots_* +Boots_FG01": each part shows or hides the layers it matches, in order.</summary>
static class LayerView
{
    public static Layer[] Apply(TmxMap map, IReadOnlyCollection<Layer> shown, string changes)
    {
        var visible = shown.ToHashSet();
        foreach (var change in Text.SplitWords(changes))
        {
            if (change is not ['+' or '-', .. var name]) throw new CliError($"expected +<layer> or -<layer>, got {Text.Quote(change)}");
            var pattern = new NamePattern(name);
            var hits = map.Layers.Where(l => pattern.Matches(l.Name)).ToArray();
            if (hits.Length == 0) throw new CliError($"{map.File}: no layer matches {pattern}. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}");
            if (change[0] == '+') visible.UnionWith(hits);
            else visible.ExceptWith(hits);
        }
        return [.. map.Layers.Where(visible.Contains)];
    }
}
