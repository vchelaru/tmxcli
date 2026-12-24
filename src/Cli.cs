using TmxCli.Commands;

namespace TmxCli;

static class Cli
{
    static readonly Dictionary<string, Func<string[], string>> Commands = new()
    {
        ["info"] = InfoCommand.Run,
        ["tiles"] = TilesCommand.Run,
        ["find"] = FindCommand.Run,
        ["render"] = RenderCommand.Run,
        ["set"] = SetCommand.Run,
        ["copy"] = CopyCommand.Run,
        ["layer"] = LayerCommand.Run,
        ["resize"] = ResizeCommand.Run,
        ["objects"] = ObjectsCommand.Run,
        ["object"] = ObjectCommand.Run,
        ["tileset"] = TilesetCommand.Run,
        ["tile"] = TileCommand.Run,
        ["diff"] = DiffCommand.Run,
    };

    /// <summary>Runs one command and returns what it prints.</summary>
    public static string Run(params string[] argv)
    {
        var command = argv.FirstOrDefault();
        var args = argv.Skip(1).ToArray();
        if (command is null or "" or "--help" or "-h" || (command == "help" && args.Length == 0)) return Help.Overview();
        var name = command == "help" ? args[0] : command;
        if (!Commands.TryGetValue(name, out var run)) throw new CliError($"unknown command: {name}\nRun \"tmxcli --help\" for the command list.");
        if (command == "help" || args.Contains("--help") || args.Contains("-h")) return Help.For(Help.Find(name)!);
        return run(args);
    }
}
