namespace TmxCli;

/// <summary>What a picture shows. It is changed with parts such as "-Boots_* +Boots_FG01 =Boots_Collision", applied in order.</summary>
/// <param name="Shown">The layers whose art is drawn, in file order.</param>
/// <param name="Collision">The layers whose collision counts, in the order they apply.</param>
record LayerView(Layer[] Shown, CollisionLayer[] Collision)
{
    public LayerView Change(TmxMap map, string changes)
    {
        var shown = Shown.ToHashSet();
        var collision = Collision.ToList();
        foreach (var change in Text.SplitWords(changes))
        {
            if (change is not ['+' or '-' or '=', .. var name]) throw new CliError($"expected +<layer>, -<layer> or =<layer>, got {Text.Quote(change)}");
            var pattern = new NamePattern(name);
            var hits = map.Layers.Where(l => pattern.Matches(l.Name)).ToArray();
            if (hits.Length == 0) throw new CliError($"{map.File}: no layer matches {pattern}. Layers: {string.Join(", ", map.Layers.Select(l => Text.Quote(l.Name)))}");
            if (change[0] == '+')
            {
                shown.UnionWith(hits);
                collision.AddRange(hits.Where(l => collision.All(c => c.Layer != l)).Select(l => new CollisionLayer(l, false)));
                continue;
            }
            shown.ExceptWith(hits);
            collision.RemoveAll(c => hits.Contains(c.Layer));
            if (change[0] == '=') collision.AddRange(hits.Select(l => new CollisionLayer(l, true)));
        }
        return new([.. map.Layers.Where(shown.Contains)], [.. collision]);
    }
}

/// <param name="Replaces">Whether its tiles, those without collision too, clear the collision that the layers before it have in their cells.</param>
record CollisionLayer(Layer Layer, bool Replaces);
