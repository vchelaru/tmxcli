namespace TmxCli;

/// <param name="Type">The name of the game's collision collection it goes in.</param>
/// <param name="Points">In pixels from the cell's top-left corner, Y down, with the tile's flips applied.</param>
record CollisionShape(string Type, (double X, double Y)[] Points)
{
    /// <summary>Whether a point is inside, whichever way around the corners run.</summary>
    public bool Contains(double x, double y)
    {
        var inside = false;
        for (var i = 0; i < Points.Length; i++)
        {
            var (from, to) = (Points[i], Points[(i + 1) % Points.Length]);
            if (from.Y > y != to.Y > y && x < from.X + (to.X - from.X) * (y - from.Y) / (to.Y - from.Y)) inside = !inside;
        }
        return inside;
    }
}

/// <summary>
/// The collision shapes of a map's tiles, made as the game does.
/// FlatRedBall 1 (LayeredTileMap): a type that has shapes on any of its tiles comes from those shapes, so its tiles without one have no
/// collision, and any other collision type fills the whole cell.
/// FlatRedBall 2 (TileMapCollisions): each tile has its own shapes, or fills the whole cell when it has none.
/// </summary>
/// <param name="extra">Types that the game makes collision from although their names don't tell.</param>
/// <param name="fillsUnsupported">Whether a shape that isn't supported, such as a circle, counts as the whole cell. Otherwise it is refused.</param>
class Collision(TmxMap map, Engine engine, IReadOnlyCollection<string> extra, bool fillsUnsupported = false)
{
    /// <summary>The types with shapes, and the shapes of each tile that has them, by gid without flips.</summary>
    readonly HashSet<string> shapedTypes = [.. map.Tilesets.SelectMany(t => t.Details.Objects.Keys.Select(id => t.Details.Types.GetValueOrDefault(id))).OfType<string>()];

    /// <summary>The types that --type adds. Each must be in one of the maps' tilesets.</summary>
    public static string[] ParseTypes(Arguments args, params TmxMap[] maps)
    {
        var types = args.GetAll("type")?.Distinct().ToArray() ?? [];
        foreach (var type in types)
            if (!maps.Any(m => m.Tilesets.Any(t => t.Details.Types.ContainsValue(type)))) maps[0].GidsOfType(type);
        return types;
    }

    /// <summary>Every collision type of the map's tilesets, in tile order. Those that --type adds come last, so they don't change the others' colors.</summary>
    public string[] Types => [.. map.Tilesets.SelectMany(t => t.Details.Types.OrderBy(p => p.Key).Select(p => p.Value)).Where(t => IsCollision(t) || shapedTypes.Contains(t)).Distinct().OrderBy(extra.Contains)];

    /// <summary>A warning about the map's objects that FlatRedBall 2 also makes collision from, or nothing.</summary>
    public string[] ObjectWarning()
    {
        var count = engine == Engine.Frb1 ? 0 : map.Objects.Count(o => o.Shape is "rectangle" or "polygon" && o.Type is { } type && (IsCollision(type) || shapedTypes.Contains(type)));
        return count == 0 ? [] : [$"not included: {count} collision objects on object layers in {map.File}; \"tmxcli objects\" lists them"];
    }

    bool IsCollision(string type) => type.EndsWith("Collision", StringComparison.Ordinal) || extra.Contains(type);

    /// <summary>Says which other types the layers have, since the game may make collision from those too, or nothing.</summary>
    public string[] LeftOut(IEnumerable<Layer> layers)
    {
        var types = layers.SelectMany(l => l.Gids).Where(g => g != 0).GroupBy(Gid.WithoutFlips).Select(g => (Type: map.TypeOf(g.Key), Count: g.Count()))
            .Where(t => !string.IsNullOrEmpty(t.Type) && !IsCollision(t.Type) && !shapedTypes.Contains(t.Type)).GroupBy(t => t.Type, t => t.Count)
            .Select(g => $"{Text.Quote(g.Key!)} ({g.Sum()} cells)").Order(StringComparer.Ordinal).ToArray();
        return types.Length == 0 ? [] : [$"other tile types, not drawn or compared: {string.Join(", ", types)}; --type <name> adds one the game collides with"];
    }

    /// <summary>The shapes in each of the map's cells.</summary>
    public CollisionShape[][] Of(IEnumerable<CollisionLayer> layers)
    {
        var cells = Enumerable.Repeat(Array.Empty<CollisionShape>(), map.Width * map.Height).ToArray();
        foreach (var (layer, replaces) in layers)
        {
            // FlatRedBall 1 takes a layer's shapes from the tileset of its first tile only.
            var first = layer.Gids.FirstOrDefault(g => g != 0);
            if (first == 0) continue;
            var tileset = map.TileOf(first).Tileset;
            var byGid = new Dictionary<uint, CollisionShape[]>();
            for (var i = 0; i < cells.Length; i++)
            {
                if (layer.Gids[i] is not (not 0 and var gid)) continue;
                if (!byGid.TryGetValue(gid, out var shapes)) byGid[gid] = shapes = ShapesOf(gid, tileset, layer.Name);
                cells[i] = replaces ? shapes : [.. cells[i], .. shapes];
            }
        }
        return cells;
    }

    /// <summary>A tile's own shapes.</summary>
    public CollisionShape[] Of(uint gid) => ShapesOf(gid, map.TileOf(gid).Tileset, "");

    CollisionShape[] ShapesOf(uint gid, Tileset layerTileset, string layerName)
    {
        var (tileset, id) = map.TileOf(gid);
        var type = tileset.Details.Types.GetValueOrDefault(id);
        if (engine == Engine.Frb2) return Frb2ShapesOf();
        if (tileset.Details.Objects.TryGetValue(id, out var objects))
            return tileset != layerTileset ? [] : [.. objects.Select(o => new CollisionShape(o.Type is { Length: > 0 } own ? own : type ?? layerName, [.. PointsOf(o, map.TileName(gid)).Select(Flip)]))];
        return type != null && IsCollision(type) && !shapedTypes.Contains(type) ? [new(type, Rectangle(0, 0, map.TileWidth, map.TileHeight))] : [];

        CollisionShape[] Frb2ShapesOf()
        {
            // Other kinds of shapes are ignored, and a tile that has only those counts as having none.
            var shapes = tileset.Details.Objects.GetValueOrDefault(id, []).Where(o => o.Shape is "rectangle" or "polygon").ToArray();
            if (shapes.Length > 0) return [.. shapes.Select(o => new CollisionShape(type ?? layerName, [.. PointsOf(o, map.TileName(gid)).Select(Flip)]))];
            return type != null && (IsCollision(type) || shapedTypes.Contains(type)) ? [new(type, Rectangle(0, 0, map.TileWidth, map.TileHeight))] : [];
        }

        (double X, double Y) Flip((double X, double Y) p)
        {
            if ((gid & Gid.D) != 0) p = (p.Y, p.X);
            return ((gid & Gid.H) != 0 ? map.TileWidth - p.X : p.X, (gid & Gid.V) != 0 ? map.TileHeight - p.Y : p.Y);
        }
    }

    IEnumerable<(double X, double Y)> PointsOf(MapObject o, string tile)
    {
        if (o.Shape is not ("rectangle" or "polygon") || o.Element["rotation"] is not (null or "0"))
            return fillsUnsupported ? Rectangle(0, 0, map.TileWidth, map.TileHeight) : throw new CliError($"tile {tile} has a collision shape that is not a plain rectangle or polygon ({o.Describe()}); only those are supported");
        return o.Points is { } points ? MapObject.ParsePoints(points["points"]!).Select(p => (o.X + p.X, o.Y + p.Y)) : Rectangle(o.X, o.Y, o.Width, o.Height);
    }

    static (double X, double Y)[] Rectangle(double x, double y, double width, double height) => [(x, y), (x + width, y), (x + width, y + height), (x, y + height)];
}

/// <summary>The part of a cell that each collision type covers, so that different shapes over the same area count as the same.</summary>
class CollisionArea
{
    /// <summary>Points tried along each pixel of the cell.</summary>
    const int Detail = 2;

    readonly SortedDictionary<string, bool[]> covered = new(StringComparer.Ordinal);

    public static CollisionArea Of(TmxMap map, IEnumerable<CollisionShape> shapes)
    {
        var area = new CollisionArea();
        var (width, height) = (map.TileWidth * Detail, map.TileHeight * Detail);
        foreach (var shape in shapes)
        {
            if (!area.covered.TryGetValue(shape.Type, out var points)) area.covered[shape.Type] = points = new bool[width * height];
            for (var i = 0; i < points.Length; i++) points[i] |= shape.Contains((i % width + 0.5) / Detail, (i / width + 0.5) / Detail);
        }
        return area;
    }

    public bool IsEmpty => covered.Count == 0;

    public bool IsSameAs(CollisionArea other) => covered.Keys.SequenceEqual(other.covered.Keys) && covered.All(p => p.Value.AsSpan().SequenceEqual(other.covered[p.Key]));

    /// <summary>"SolidCollision 75%", or "none". To the nearest 5%, since points on a slope's edge fall to either side.</summary>
    public override string ToString() => IsEmpty ? "none" : string.Join(" + ", covered.Select(p => $"{p.Key} {Math.Max(5, Math.Round(20.0 * p.Value.Count(c => c) / p.Value.Length) * 5)}%"));
}
