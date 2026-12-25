namespace TmxCli;

/// <summary>A command that edits a map: tmxcli &lt;name&gt; &lt;in.tmx&gt; &lt;out.tmx&gt; [options].</summary>
/// <param name="WithValue">Its options that take a value, separated by spaces.</param>
/// <param name="Switches">Its options that don't, separated by spaces.</param>
/// <param name="Edit">Puts the edits in the editor and returns what to print. It saves nothing, so a batch can run it too.</param>
record EditCommand(string Name, string WithValue, string Switches, Func<TmxMap, Arguments, MapEditor, string> Edit)
{
    public string Run(string[] argv)
    {
        var args = new Arguments(Name, argv, 2, WithValue, Switches);
        var map = new TmxMap(args.Positional[0]);
        var editor = new MapEditor(map);
        var output = Edit(map, args, editor);
        editor.Save(args.Positional[1]);
        return output;
    }
}
