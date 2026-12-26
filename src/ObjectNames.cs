namespace TmxCli;

/// <summary>Tells which objects of a map share a name. Tiled allows that.</summary>
static class ObjectNames
{
    public static string Of(MapObject o) => o.Element["name"] ?? "";

    public static IEnumerable<MapObject[]> Shared(TmxMap map) => map.Objects.Where(o => Of(o) != "").GroupBy(Of).Where(g => g.Count() > 1).Select(g => g.ToArray());

    /// <summary>"Door" on object 3 in Doors, object 9 in "Other Doors".</summary>
    public static string Describe(MapObject[] objects) => Describe(objects.Select(o => (o, o.Id)));

    static string Describe(IEnumerable<(MapObject Object, int Id)> objects) =>
        $"{Text.Quote(Of(objects.First().Object))} on {string.Join(", ", objects.Select(o => $"object {o.Id} in {Text.Quote(o.Object.Group["name"] ?? "")}"))}";

    /// <summary>What to print after an object got a name that others in the map have already, or nothing.</summary>
    public static string Note(TmxMap map, string name, int id) => Note([Having(map, name).Where(o => o.Id != id)]);

    /// <summary>The same for copies of objects, whose names can also be those of other copies.</summary>
    public static string Note(TmxMap map, MapObject[] originals, int[] copies) =>
        Note(originals.Zip(copies).GroupBy(c => Of(c.First)).Where(g => g.Key != "").Select(g => Having(map, g.Key).Concat(g.Count() > 1 ? g : [])));

    static IEnumerable<(MapObject Object, int Id)> Having(TmxMap map, string name) => map.Objects.Where(o => name != "" && Of(o) == name).Select(o => (o, o.Id));

    static string Note(IEnumerable<IEnumerable<(MapObject Object, int Id)>> others)
    {
        var shared = others.Where(o => o.Any()).Select(Describe).ToArray();
        return shared.Length == 0 ? "" : $"\nnames that other objects have too: {string.Join("; ", shared)}";
    }
}
