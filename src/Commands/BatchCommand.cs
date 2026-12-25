using System.Text;

namespace TmxCli.Commands;

static class BatchCommand
{
    static readonly EditCommand[] Edits = [SetCommand.Command, CopyCommand.Command, LayerCommand.Command, ResizeCommand.Command, ObjectCommand.Command];

    public static string Run(string[] argv)
    {
        var args = new Arguments("batch", argv, 2, "file", "stdin");
        var text = args.OneOf("file", "stdin") == "file" ? ReadFile(args.Get("file")!) : ReadStdin();
        var output = args.Positional[1];
        var map = new TmxMap(args.Positional[0]);
        new MapEditor(map).CheckOutput(output);

        var results = new List<string>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line == "" || line[0] == '#') continue;
            try
            {
                var words = Split(line);
                var command = Edits.FirstOrDefault(c => c.Name == words[0])
                    ?? throw new CliError($"a batch runs only {string.Join(", ", Edits.Select(c => c.Name))}, not {Text.Quote(words[0])}");
                var editor = new MapEditor(map);
                var result = command.Edit(map, new Arguments(command.Name, words[1..], 0, command.WithValue, command.Switches), editor);
                // What the next command would read if this one had run on its own and saved.
                map = new TmxMap(output, editor.Apply());
                results.Add($"line {i + 1}: {result.Replace("\n", "\n  ")}");
            }
            catch (Exception e) when (e is CliError or IOException or UnauthorizedAccessException)
            {
                throw new CliError($"line {i + 1} failed, so nothing was written: {line}\n{e.Message}");
            }
        }
        if (results.Count == 0) throw new CliError("the batch has no commands");
        new MapEditor(map).Save(output);
        return string.Join("\n", results);
    }

    static string ReadFile(string file) => File.Exists(file) ? File.ReadAllText(file) : throw new CliError($"file not found: {file}");

    static string ReadStdin()
    {
        // Console.In would decode with the console's code page.
        using var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Splits on spaces outside quotes. Quotes are single or double, and a backslash is an ordinary character.</summary>
    static string[] Split(string line)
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
        words.Add(word!.ToString());
        return [.. words];
    }
}
