using System.Globalization;

namespace TmxCli;

/// <summary>Numbers as Tiled writes them: a period for decimals, whatever the machine's language.</summary>
static class Num
{
    public static double Parse(string text) => TryParse(text) ?? throw new CliError($"not a number: {text}");

    public static double? TryParse(string text) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var value)
        && double.IsFinite(value) ? value : null;

    public static string Format(double value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses "x,y".</summary>
    public static (double X, double Y) ParsePair(string pair) =>
        pair.Split(',') is [var x, var y] && TryParse(x) is { } px && TryParse(y) is { } py ? (px, py) : throw new CliError($"expected two numbers x,y: {pair}");
}
