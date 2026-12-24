using System.Text.Json;

namespace TmxCli;

/// <summary>An instance placed in a Glue screen. X and Y are pixels from the map's top-left corner, Y down.</summary>
record GlueItem(string Name, string Type, double X, double Y)
{
    /// <summary>The placed instances of a .glsj, lists included, in file order. Objects that set neither X nor Y are left out.</summary>
    public static List<GlueItem> Read(string file)
    {
        if (!File.Exists(file)) throw new CliError($"file not found: {file}");
        var items = new List<GlueItem>();
        try
        {
            // ReadAllText drops the byte order mark, which JsonDocument refuses.
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("NamedObjects", out _))
                throw new CliError($"{file}: not a Glue screen; it has no NamedObjects");
            Add(json.RootElement, "NamedObjects");
        }
        catch (JsonException e) { throw new CliError($"{file}: not valid JSON: {e.Message}"); }
        return items;

        void Add(JsonElement owner, string list)
        {
            foreach (var item in Array(owner, list))
            {
                var (x, y) = (Position(item, "X"), Position(item, "Y"));
                // The map's top-left corner is the world's 0,0, and FlatRedBall's Y points up.
                if (x != null || y != null) items.Add(new(String(item, "InstanceName"), String(item, "SourceClassType"), x ?? 0, -(y ?? 0)));
                Add(item, "ContainedObjects");
            }
        }

        static IEnumerable<JsonElement> Array(JsonElement owner, string name) =>
            owner.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

        static string String(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) ? value.ToString() : "";

        static double? Position(JsonElement item, string member)
        {
            foreach (var set in Array(item, "InstructionSaves"))
                if (String(set, "Member") == member && set.TryGetProperty("Value", out var value) && value.ValueKind == JsonValueKind.Number) return value.GetDouble();
            return null;
        }
    }
}
