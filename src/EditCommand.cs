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
        new MapEditor(map).CheckOutput(args.Positional[1]);
        var (edited, output) = Apply(map, args, args.Positional[1]);
        new MapEditor(edited).Save(args.Positional[1]);
        return output;
    }

    /// <returns>The map as it will be in the output file, and what to print. Nothing is saved.</returns>
    public (TmxMap Edited, string Output) Apply(TmxMap map, Arguments args, string outputFile)
    {
        var (original, renumbered) = (map, "");
        var editor = new MapEditor(map);
        string output;
        try { output = Edit(map, args, editor); }
        catch (TilesetOverlapException)
        {
            // Give the grown tileset room first, as Tiled does when it saves.
            editor = new(map);
            renumbered = new TilesetNumbers(map).Write(editor);
            map = new(map.File, editor.Apply());
            editor = new(map);
            output = Edit(map, args, editor);
        }
        if (renumbered != "") output += $"\na tileset had grown into the next one's numbers, so the map was {renumbered}";
        var edited = new TmxMap(outputFile, editor.Apply());
        new MapEditor(edited).CheckTilesets(original.File);
        ObjectNames.Check(original, edited);
        return (edited, output);
    }
}
