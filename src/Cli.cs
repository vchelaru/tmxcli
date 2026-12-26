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
        ["set"] = SetCommand.Command.Run,
        ["replace"] = ReplaceCommand.Command.Run,
        ["paint"] = PaintCommand.Command.Run,
        ["block"] = BlockCommands.Block.Run,
        ["cut"] = BlockCommands.Cut.Run,
        ["move"] = BlockCommands.Move.Run,
        ["copy"] = CopyCommand.Command.Run,
        ["layer"] = LayerCommand.Command.Run,
        ["insert"] = InsertCommand.Command.Run,
        ["resize"] = ResizeCommand.Command.Run,
        ["objects"] = ObjectsCommand.Run,
        ["object"] = ObjectCommand.Command.Run,
        ["batch"] = BatchCommand.Run,
        ["map-tileset"] = MapTilesetCommand.Command.Run,
        ["new-map"] = NewMapCommand.Run,
        ["new-tileset"] = NewTilesetCommand.Run,
        ["tileset"] = TilesetCommand.Run,
        ["refresh-tileset"] = RefreshTilesetCommand.Run,
        ["tile"] = TileCommand.Run,
        ["terrain"] = TerrainCommand.Run,
        ["diff"] = DiffCommand.Run,
        ["check"] = CheckCommand.Run,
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
