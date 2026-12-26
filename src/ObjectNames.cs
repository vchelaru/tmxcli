namespace TmxCli;

/// <summary>Tells which objects of a map share a name. Tiled allows that.</summary>
static class ObjectNames
{
    public static string Of(MapObject o) => o.Element["name"] ?? "";

    public static IEnumerable<MapObject[]> Shared(TmxMap map) => map.Objects.Where(o => Of(o) != "").GroupBy(Of).Where(g => g.Count() > 1).Select(g => g.ToArray());

    /// <summary>"Door" on object 3 in Doors, object 9 in "Other Doors".</summary>
    public static string Describe(MapObject[] objects) =>
        $"{Text.Quote(Of(objects[0]))} on {string.Join(", ", objects.Select(o => $"object {o.Id} in {Text.Quote(o.Group["name"] ?? "")}"))}";

    /// <summary>What to print after objects got names that others in the map have already, or nothing.</summary>
    /// <param name="itself">The id of the object that gets the name, when it was there before.</param>
    public static string Note(TmxMap map, IEnumerable<string> names, int? itself = null)
    {
        var others = names.Distinct().Select(n => map.Objects.Where(o => n != "" && Of(o) == n && o.Id != itself).ToArray()).Where(o => o.Length > 0).ToArray();
        return others.Length == 0 ? "" : $"\nnames that other objects have too: {string.Join("; ", others.Select(Describe))}";
    }
}
