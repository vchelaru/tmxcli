using System.Text.Encodings.Web;
using System.Text.Json;

namespace TmxCli;

static class Text
{
    /// <summary>The name as it is, or in quotes when it has a space or another character that would be hard to read.</summary>
    public static string Quote(string name) => name != "" && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-')
        ? name
        : $"\"{JsonEncodedText.Encode(name, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}
