namespace TmxCli.Commands;

/// <summary>The commands that work on whole blocks of terrain.</summary>
static class BlockCommands
{
    public static readonly EditCommand Block = new("block", "like from box layer to-layer open", "no-join", Paint);
    public static readonly EditCommand Cut = new("cut", "like from box layer to-layer", "", CutOut);
    public static readonly EditCommand Move = new("move", "box to like from layer under open", "no-join", MoveBlock);

    static string Paint(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        if (Patches(map, args) is { } patches) return PatchPainter.Paint(map, Source(map, args), patches, box, OpenSides(args), !args.Has("no-join"), editor);
        var painter = new BlockPainter(map, Examples(map, args));
        painter.Paint(box, OpenSides(args), !args.Has("no-join"));
        return painter.Save(editor);
    }

    static string CutOut(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        if (Patches(map, args) != null) throw new CliError("cut needs examples that are rectangles; a --like has a patch with an irregular outline, for which \"tmxcli paint --like\" with --erase takes terrain away");
        var painter = new BlockPainter(map, Examples(map, args), isCut: true);
        painter.Cut(box, args.Get("to-layer"));
        return painter.Save(editor);
    }

    static string MoveBlock(TmxMap map, Arguments args, MapEditor editor)
    {
        var box = CellBox.Parse(map, args.Require("box"));
        var to = args.Require("to");
        if (to.Split(',').Length == 2) to += $",{box.Width},{box.Height}";
        var next = CellBox.Parse(map, to);
        var only = args.GetAll("layer")?.ToArray();
        var under = args.Get("under") is { } older ? new TmxMap(older) : null;
        if (under != null && (under.Width, under.Height) != (map.Width, map.Height)) throw new CliError($"{under.File} is {under.Width}x{under.Height} but the map is {map.Width}x{map.Height}");

        var isResized = (next.Width, next.Height) != (box.Width, box.Height);
        BlockExample? block;
        try { block = new BlockExample(map, box, map, only, null); }
        // Not a block of terrain, but maybe another kind of thing.
        catch (CliError) when (!isResized && !args.Has("like") && !args.Has("open") && !args.Has("no-join")) { block = null; }
        catch (CliError) when (PatchExample.Find(map, box, map, null, null) != null) { throw Irregular(); }
        if (block is not { IsSolidGround: true } && !isResized && !args.Has("like") && !args.Has("open") && !args.Has("no-join")) return MoveThing();

        if (args.Has("like") && Patches(map, args) != null || PatchExample.Find(map, box, map, block!.ArtLayer, null) != null)
            throw Irregular();
        var painter = new BlockPainter(map, [block!, .. args.Has("like") ? Examples(map, args, block!.Layers[0].Layer) : []]);
        // What else stands in the box, such as a sign or an enemy, goes along.
        var rest = new Thing(map, box, null, [.. block!.Layers.Select(l => l.Layer)], refuse: false);
        var goesAlong = !isResized && only == null && !rest.IsEmpty;
        if (goesAlong) rest.TakeAway(painter.CellsOfLayer, under).ToList().ForEach(painter.Note);
        painter.TakeAway(box, under, next);
        painter.Paint(next, OpenSides(args), !args.Has("no-join"));
        if (rest.IsEmpty) return painter.Save(editor);
        if (!goesAlong)
            return painter.Save(editor) + $"\nalso in the box, but not moved{(isResized ? " because the size changes" : "")}: {rest.Contents}";
        rest.Put(map, painter.CellsOfLayer, next.Left, next.Top).ToList().ForEach(painter.Note);
        MoveObjects(rest);
        return string.Join("\n", [painter.Save(editor), .. rest.Describe("move", next.Left, next.Top)]);

        string MoveThing()
        {
            var thing = new Thing(map, box, only, [], refuse: true);
            if (thing.IsEmpty) throw thing.Nothing("move", next.Left, next.Top);
            var cells = new Dictionary<string, uint[]>();
            var guessed = thing.TakeAway(CellsOf, under);
            if (under == null) thing.PutCollisionBack(CellsOf);
            string[] notes = [.. guessed, .. thing.Put(map, CellsOf, next.Left, next.Top)];
            MoveObjects(thing);
            return string.Join("\n", [editor.SetCells(cells), .. thing.Describe("move", next.Left, next.Top), .. notes]);

            uint[] CellsOf(string name) => cells.TryGetValue(name, out var gids) ? gids : cells[name] = [.. map.FindLayer(name).Gids];
        }

        static CliError Irregular() => new("a patch with an irregular outline keeps its size and shape when it moves: pass only --box and --to x,y. For another size, move it away and paint a new one with \"tmxcli paint\"");

        void MoveObjects(Thing thing)
        {
            foreach (var o in thing.Objects) editor.MoveObject(o, (next.Left - box.Left) * map.TileWidth, (next.Top - box.Top) * map.TileHeight);
        }
    }

    static TmxMap Source(TmxMap map, Arguments args) => args.Get("from") is { } from ? CopyCommand.ReadSource(map, from) : map;

    /// <summary>The examples as patches if one of them isn't a rectangle, else null.</summary>
    static PatchExample[]? Patches(TmxMap map, Arguments args)
    {
        var source = Source(map, args);
        var only = args.GetAll("layer")?.ToArray();
        var boxes = (args.GetAll("like") ?? []).Select(like => CellBox.Parse(source, like, "like")).ToArray();
        var layers = boxes.Select(ArtLayer).ToArray();
        if (!boxes.Zip(layers).Any(b => PatchExample.Find(source, b.First, map, b.Second, null) != null)) return null;
        return [.. boxes.Zip(layers).Select(b => PatchExample.Find(source, b.First, map, b.Second, args.Get("to-layer"), allowRectangle: true)
            ?? throw new CliError($"--like {b.First}: no terrain ends there; the box must hold a whole patch"))];

        // The layer that a rectangle there would be on, or null when there is none.
        string? ArtLayer(CellBox box)
        {
            try { return new BlockExample(source, box, map, only, null).ArtLayer; }
            catch (CliError) { return only?.FirstOrDefault(l => source.FindLayer(l).Visible); }
        }
    }

    static BlockExample[] Examples(TmxMap map, Arguments args, string? artLayer = null)
    {
        if (!args.Has("like")) throw new CliError("--like is required: the box of a block to paint like");
        var source = Source(map, args);
        return [.. args.GetAll("like")!.Select(like => new BlockExample(source, CellBox.Parse(source, like, "like"), map, args.GetAll("layer")?.ToArray(), artLayer ?? args.Get("to-layer")))];
    }

    public static Sides OpenSides(Arguments args) => SidesOf(args, "open");

    public static Sides SidesOf(Arguments args, string option) => (args.Get(option) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Aggregate(Sides.None, (all, side) => all | side switch
    {
        "left" => Sides.Left,
        "right" => Sides.Right,
        "top" => Sides.Top,
        "bottom" => Sides.Bottom,
        _ => throw new CliError($"--{option} takes left, right, top and bottom, separated by commas: {side}"),
    });
}
