namespace TmxCli;

/// <summary>Custom properties of a map, layer, object or tile: reading them, and the --prop and --remove-prop options.</summary>
static class Properties
{
    public const string Options = "prop remove-prop";
    const string Order = "name type propertytype value";
    static readonly string[] Types = ["string", "int", "float", "bool", "color", "file", "object"];

    public static IEnumerable<XmlElement> Of(XmlElement owner) => owner.First("properties")?.All("property") ?? [];

    /// <summary>One line per property: "Speed = 3 (int)".</summary>
    public static IEnumerable<string> Describe(string source, XmlElement owner, string indent) => Of(owner).Select(p =>
        $"{indent}{p["name"]} = {(p.Children.Count > 0 ? "..." : ValueOf(source, p))}{(TypeOf(p) == "string" ? "" : $" ({TypeOf(p)})")}");

    static string TypeOf(XmlElement property) => property["type"] is { Length: > 0 } type ? type : "string";

    // Tiled writes a value with line breaks as the element's text.
    static string ValueOf(string source, XmlElement property) => property["value"] ?? XmlElement.Unescape(source[property.ContentStart..property.ContentEnd]);

    /// <summary>What --prop and --remove-prop ask for.</summary>
    public class Changes
    {
        readonly List<(string Name, string? Type, string Value)> set = [];
        readonly List<string> removed = [];

        public Changes(Arguments args)
        {
            foreach (var option in args.GetAll("prop") ?? []) set.Add(Parse(option));
            removed.AddRange(args.GetAll("remove-prop") ?? []);
            if (Names.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new CliError($"property {Text.Quote(twice.Key)} is given twice");
        }

        public IEnumerable<string> Names => set.Select(s => s.Name).Concat(removed);
        public bool Any => set.Count + removed.Count > 0;
        public bool Sets => set.Count > 0;

        static (string, string?, string) Parse(string option)
        {
            var equals = option.IndexOf('=');
            if (equals < 1) throw new CliError($"expected --prop <name>=<value> or <name>:<type>=<value>: {option}");
            var (name, value) = (option[..equals], option[(equals + 1)..]);
            var type = Types.FirstOrDefault(t => name.EndsWith(":" + t, StringComparison.Ordinal));
            if (type != null) name = name[..^(type.Length + 1)];
            return name == "" ? throw new CliError($"a property needs a name: {option}") : (name, type, value);
        }

        /// <summary>The new owner's properties element, or "" when there is none.</summary>
        public string Render(TextEditor editor, string lead) => set.Count == 0 ? "" : Block(editor, lead, set);

        /// <returns>The &lt;properties&gt; element when the changes empty it. The caller removes it with the owner's other emptied children.</returns>
        public XmlElement? Apply(TextEditor editor, string source, XmlElement owner)
        {
            var old = Of(owner).ToArray();
            var gone = old.Where(p => removed.Contains(p["name"]!)).ToArray();
            var added = new List<(string Name, string? Type, string Value)>();
            foreach (var change in set)
                if (old.FirstOrDefault(p => p["name"] == change.Name) is { } property) Change(editor, source, property, change.Type, change.Value);
                else added.Add(change);

            var properties = owner.First("properties");
            if (properties == null)
            {
                if (added.Count > 0) editor.Prepend(owner, Block(editor, editor.ChildLead(owner), added));
                return null;
            }
            if (added.Count == 0 && gone.Length > 0 && gone.Length == properties.Children.Count) return properties;
            foreach (var property in gone) editor.Remove(property);
            var lead = editor.ChildLead(properties);
            foreach (var group in Sorted(added).GroupBy(a => old.FirstOrDefault(p => string.CompareOrdinal(p["name"], a.Name) > 0)))
            {
                var text = string.Concat(group.Select(a => lead + Property(editor, a)));
                if (group.Key is { } next) editor.Replace(editor.LeadStart(next), editor.LeadStart(next), text);
                else editor.Append(properties, text);
            }
            return null;
        }

        static void Change(TextEditor editor, string source, XmlElement property, string? type, string value)
        {
            var oldType = TypeOf(property);
            if ((type ?? oldType) is var newType && (!Types.Contains(newType) || property["propertytype"] != null))
                throw new CliError($"property {Text.Quote(property["name"]!)} has a custom type; change it in Tiled");
            Check(property["name"]!, newType, value);
            if (newType != oldType) editor.SetOrRemoveAttribute(property, "type", newType == "string" ? null : newType, Order);
            if (value == ValueOf(source, property)) return;
            if (property["value"] == null && !property.IsSelfClosing) editor.Replace(property.ContentStart, property.ContentEnd, XmlElement.EscapeAttribute(value));
            else editor.SetAttribute(property, "value", value, Order);
        }
    }

    // Tiled writes them sorted by name.
    static IEnumerable<(string Name, string? Type, string Value)> Sorted(IEnumerable<(string Name, string? Type, string Value)> properties) =>
        properties.OrderBy(p => p.Name, StringComparer.Ordinal);

    static string Block(TextEditor editor, string lead, IEnumerable<(string Name, string? Type, string Value)> properties) =>
        $"{lead}<properties>{string.Concat(Sorted(properties).Select(p => editor.Deeper(lead) + Property(editor, p)))}{lead}</properties>";

    static string Property(TextEditor editor, (string Name, string? Type, string Value) p)
    {
        Check(p.Name, p.Type ?? "string", p.Value);
        var type = p.Type is null or "string" ? "" : $" type=\"{p.Type}\"";
        return $"<property name=\"{XmlElement.EscapeAttribute(p.Name)}\"{type} value=\"{XmlElement.EscapeAttribute(p.Value)}\"{editor.SelfClose}";
    }

    static void Check(string name, string type, string value)
    {
        var ok = type switch
        {
            "int" or "object" => int.TryParse(value, out _),
            "float" => Num.TryParse(value) != null,
            "bool" => value is "true" or "false",
            "color" => value == "" || Tint.TryParse(value) != null,
            _ => true,
        };
        if (!ok) throw new CliError($"{value} is not a value for the {type} property {Text.Quote(name)}");
    }
}
