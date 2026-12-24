using System.Globalization;

namespace TmxCli;

/// <summary>A layer's tintcolor. Tiled writes #rrggbb, or #aarrggbb when it has alpha.</summary>
record struct Tint(byte A, byte R, byte G, byte B)
{
    public static readonly Tint None = new(255, 255, 255, 255);

    public static Tint? TryParse(string text)
    {
        if (text.Length is not (7 or 9) || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var argb)) return null;
        if (text.Length == 7) argb |= 0xFF000000;
        return new((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
    }

    public static Tint Of(XmlElement layer) => string.IsNullOrEmpty(layer["tintcolor"])
        ? None
        : TryParse(layer["tintcolor"]!) ?? throw new CliError($"layer {Text.Quote(layer["name"] ?? "")} has an unreadable tint {layer["tintcolor"]}");
}
