namespace TmxCli;

/// <summary>
/// Finds objects that share a name. FlatRedBall crashes on them while it loads the map, without saying which: LayeredTileMap puts
/// the named objects of all object groups in one dictionary by name, and tile objects in another.
/// </summary>
static class ObjectNames
{
    public static IEnumerable<MapObject[]> Duplicates(TmxMap map) => map.Objects.Where(o => NameOf(o) != "").GroupBy(KeyOf).Where(g => g.Count() > 1).Select(g => g.ToArray());

    /// <summary>"Door" on object 3 in Doors, object 9 in "Other Doors".</summary>
    public static string Describe(MapObject[] objects) =>
        $"{Text.Quote(NameOf(objects[0]))} on {string.Join(", ", objects.Select(o => $"object {o.Id} in {Text.Quote(o.Group["name"] ?? "")}"))}";

    /// <summary>Refuses an edit that gives an object a name another one has. Duplicates that were there before are let through.</summary>
    public static void Check(TmxMap before, TmxMap after)
    {
        foreach (var objects in Duplicates(after))
            if (objects.Length > before.Objects.Count(o => KeyOf(o) == KeyOf(objects[0])))
                throw new CliError($"two objects would share a name, which crashes the game when it loads the map: {Describe(objects)}. Use another name");
    }

    static (string Name, bool IsTile) KeyOf(MapObject o) => (NameOf(o), o.Shape == "tile");

    /// <summary>An object without a name goes by its "name" property.</summary>
    static string NameOf(MapObject o) => o.Element["name"] is { Length: > 0 } name ? name
        : Properties.Of(o.Element).FirstOrDefault(p => "name".Equals(p["name"], StringComparison.OrdinalIgnoreCase))?["value"] ?? "";
}
