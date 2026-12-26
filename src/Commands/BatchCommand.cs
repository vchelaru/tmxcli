using System.Text;

namespace TmxCli.Commands;

static class BatchCommand
{
    static readonly EditCommand[] Edits = [SetCommand.Command, ReplaceCommand.Command, PaintCommand.Command, BlockCommands.Block, BlockCommands.Cut, BlockCommands.Move, CopyCommand.Command, LayerCommand.Command, ResizeCommand.Command, InsertCommand.Command, ObjectCommand.Command, MapTilesetCommand.Command];

    public static string Run(string[] argv)
    {
        var args = new Arguments("batch", argv, 2, "file", "stdin", least: 1);
        var text = args.OneOf("file", "stdin") == "file" ? ReadFile(args.Get("file")!) : ReadStdin();
        var output = args.Positional[^1];
        var results = new List<string>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var start = Array.FindIndex(lines, l => l.Trim() is not ("" or ['#', ..]));
        TmxMap map;
        if (start >= 0 && Text.SplitWords(lines[start].Trim()) is ["new-map", .. var options])
        {
            if (args.Positional.Count == 2) throw new CliError("a batch that starts with new-map takes only the path of the new map");
            (map, var made) = InLine(start, () => NewMapCommand.Make(new Arguments("new-map", options, 0, NewMapCommand.Options, NewMapCommand.Switches), output));
            results.Add($"line {start + 1}: {made.Replace("\n", "\n  ")}");
            start++;
        }
        else if (args.Positional.Count == 2) map = new TmxMap(args.Positional[0]);
        else throw new CliError("give <in.tmx> and <out.tmx>. Only a batch whose first line is new-map takes just the new map's path");
        new MapEditor(map).CheckOutput(output);

        for (var i = Math.Max(start, 0); i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line == "" || line[0] == '#') continue;
            (map, var result) = InLine(i, () =>
            {
                var words = Text.SplitWords(line);
                if (words[0] == "new-map") throw new CliError("new-map can only be the first line of a batch");
                var command = Edits.FirstOrDefault(c => c.Name == words[0])
                    ?? throw new CliError($"a batch runs only {string.Join(", ", Edits.Select(c => c.Name))}, not {Text.Quote(words[0])}");
                // The next command gets what it would read if this one had run on its own and saved.
                return command.Apply(map, new Arguments(command.Name, words[1..], 0, command.WithValue, command.Switches), output);
            });
            results.Add($"line {i + 1}: {result.Replace("\n", "\n  ")}");
        }
        if (results.Count == 0) throw new CliError("the batch has no commands");
        new MapEditor(map).Save(output);
        return string.Join("\n", results);

        (TmxMap, string) InLine(int i, Func<(TmxMap, string)> run)
        {
            try { return run(); }
            catch (Exception e) when (e is CliError or IOException or UnauthorizedAccessException)
            {
                throw new CliError($"line {i + 1} failed, so nothing was written: {lines[i].Trim()}\n{e.Message}");
            }
        }
    }

    static string ReadFile(string file) => File.Exists(file) ? File.ReadAllText(file) : throw new CliError($"file not found: {file}");

    static string ReadStdin()
    {
        // Console.In would decode with the console's code page.
        using var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
