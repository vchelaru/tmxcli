using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TmxCli;

static class Text
{
    /// <summary>The name as it is, or in quotes when it has a space or another character that would be hard to read.</summary>
    public static string Quote(string name) => name != "" && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-')
        ? name
        : $"\"{JsonEncodedText.Encode(name, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";

    /// <summary>Splits on spaces outside quotes. Quotes are single or double, and a backslash is an ordinary character.</summary>
    public static string[] SplitWords(string line)
    {
        var words = new List<string>();
        StringBuilder? word = null;
        var quote = '\0';
        foreach (var c in line)
        {
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                else word!.Append(c);
            }
            else if (char.IsWhiteSpace(c))
            {
                if (word != null) words.Add(word.ToString());
                word = null;
            }
            else
            {
                word ??= new();
                if (c is '"' or '\'') quote = c;
                else word.Append(c);
            }
        }
        if (quote != '\0') throw new CliError($"a {quote} is not closed");
        if (word != null) words.Add(word.ToString());
        return [.. words];
    }
}
