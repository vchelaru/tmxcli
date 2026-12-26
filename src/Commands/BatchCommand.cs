using System.Text;

namespace TmxCli.Commands;

static class BatchCommand
{
    static readonly EditCommand[] Edits = [SetCommand.Command, PaintCommand.Command, BlockCommands.Block, BlockCommands.Cut, BlockCommands.Move, CopyCommand.Command, LayerCommand.Command, ResizeCommand.Command, InsertCommand.Command, ObjectCommand.Command, MapTilesetCommand.Command];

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
                var words = Text.SplitWords(line);
                var command = Edits.FirstOrDefault(c => c.Name == words[0])
                    ?? throw new CliError($"a batch runs only {string.Join(", ", Edits.Select(c => c.Name))}, not {Text.Quote(words[0])}");
                // The next command gets what it would read if this one had run on its own and saved.
                (map, var result) = command.Apply(map, new Arguments(command.Name, words[1..], 0, command.WithValue, command.Switches), output);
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
}
