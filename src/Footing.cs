namespace TmxCli;

/// <summary>What a collision type is for someone who walks and jumps.</summary>
enum Ground { Solid, OneWay, Ladder, None }

/// <summary>Reads from the types' names what each is. A name that tells nothing isn't counted, unless it is the map's most common collision.</summary>
class GroundTypes
{
    static readonly (string Word, Ground Kind)[] Words = [("jumpthrough", Ground.OneWay), ("jumpthru", Ground.OneWay), ("oneway", Ground.OneWay), ("passthrough", Ground.OneWay), ("semisolid", Ground.OneWay),
        ("cloud", Ground.OneWay), ("platform", Ground.OneWay), ("ladder", Ground.Ladder), ("climb", Ground.Ladder), ("solid", Ground.Solid)];
    static readonly (string Name, Ground Kind)[] Names = [("ground", Ground.Solid), ("one-way", Ground.OneWay), ("ladder", Ground.Ladder), ("none", Ground.None)];

    readonly Dictionary<string, Ground> kinds = [];

    /// <param name="cells">How many cells of the map each type has.</param>
    /// <param name="solid">The types that make collision shapes. Of the others only ladders matter.</param>
    /// <param name="given">What --as says, as "Vine=ladder".</param>
    public GroundTypes(Dictionary<string, int> cells, HashSet<string> solid, IEnumerable<string> given)
    {
        foreach (var type in cells.Keys)
            if (Words.FirstOrDefault(w => type.Replace("-", "").Replace("_", "").Replace(" ", "").Contains(w.Word, StringComparison.OrdinalIgnoreCase)) is { Word: not null } word) kinds[type] = word.Kind;
        foreach (var (type, kind) in given.Select(Parse)) kinds[type] = kind;
        if (cells.Keys.Where(solid.Contains).OrderByDescending(t => cells[t]).FirstOrDefault(t => !kinds.TryGetValue(t, out var kind) || kind is Ground.Solid or Ground.None) is { } most) kinds.TryAdd(most, Ground.Solid);
        foreach (var type in cells.Keys) kinds.TryAdd(type, Ground.None);
        Description = string.Join("; ", Names.Select(n => (n.Name, Types: cells.Keys.Where(t => kinds[t] == n.Kind && (n.Kind == Ground.Ladder || solid.Contains(t))).Order(StringComparer.Ordinal).ToArray())).Where(n => n.Types.Length > 0)
            .Select(n => $"{(n.Name == "none" ? "not counted" : n.Name)}: {string.Join(", ", n.Types.Select(Text.Quote))}"));
    }

    public string Description { get; }
    public Ground this[string type] => kinds.GetValueOrDefault(type, Ground.None);

    public static (string Type, Ground Kind) Parse(string text) => text.LastIndexOf('=') is > 0 and var at && Names.FirstOrDefault(n => n.Name == text[(at + 1)..]) is { Name: not null } name
        ? (text[..at], name.Kind) : throw new CliError($"--as takes <type>=ground, one-way, ladder or none, such as Vine=ladder: {text}");
}

/// <param name="From">The cell to stand in before, and the one after.</param>
/// <param name="Cells">How high or wide it is, in cells.</param>
/// <param name="Whole">What it would be without the platforms or the way around that make it less.</param>
record Jump((int X, int Y) From, (int X, int Y) To, double Cells, double Whole);

/// <summary>
/// Finds the steps up and the gaps that a map's collision asks for. The collision is cut into upright lines, 16 to a cell. Where ground on one line is
/// about as high as on the next, one can walk, so a slope is no step. What can be walked along is one piece, and jumps, falls and ladders join the pieces.
/// </summary>
class Footing
{
    /// <summary>Lines in each cell.</summary>
    const int Lines = 16;

    readonly int width, height, cellHeight;
    readonly double lineWidth;
    /// <summary>What walking gets over from one line to the next: a quarter of a cell.</summary>
    readonly double bump;
    /// <summary>What is solid on each line, from the top down, and where one can stand.</summary>
    readonly List<(double Top, double Bottom)>[] solid;
    readonly Place[][] places;
    readonly Dictionary<int, List<(int To, double Rise, double Gap)>> ways = [];
    readonly List<(Place From, Place To, double Rise)> steps = [];
    readonly List<(Place From, Place To, double Gap)> gaps = [];
    readonly Dictionary<int, (int First, int Last)> reach = [];

    /// <param name="Line">Where, counted from the map's left.</param>
    /// <param name="Y">In pixels.</param>
    record Place(int Line, double Y, bool IsOneWay) { public int Piece { get; set; } = -1; }

    /// <param name="shapes">The collision in each cell.</param>
    /// <param name="ladders">Whether a cell has a ladder.</param>
    public Footing(TmxMap map, IReadOnlyList<IReadOnlyList<CollisionShape>> shapes, GroundTypes types, Func<int, bool> ladders)
    {
        (width, height, cellHeight, lineWidth, bump) = (map.Width * Lines, map.Height * map.TileHeight, map.TileHeight, map.TileWidth / (double)Lines, map.TileHeight / 4.0);
        (solid, places) = (new List<(double, double)>[width], new Place[width][]);
        var cut = new Dictionary<(CollisionShape, int), (double Top, double Bottom)?>();
        for (var line = 0; line < width; line++)
        {
            var (full, thin) = (new List<(double Top, double Bottom)>(), new List<(double Top, double Bottom)>());
            for (var row = 0; row < map.Height; row++)
                foreach (var shape in shapes[row * map.Width + line / Lines])
                {
                    var kind = types[shape.Type];
                    if (kind is not (Ground.Solid or Ground.OneWay)) continue;
                    if (!cut.TryGetValue((shape, line % Lines), out var part)) cut[(shape, line % Lines)] = part = Cut(shape, (line % Lines + 0.5) * lineWidth);
                    if (part is var (top, bottom)) (kind == Ground.Solid ? full : thin).Add((top + row * cellHeight, bottom + row * cellHeight));
                }
            solid[line] = Joined(full);
            places[line] = [.. solid[line].Select(s => new Place(line, s.Top, false)).Concat(Joined(thin).Where(t => !IsSolid(line, t.Top)).Select(t => new Place(line, t.Top, true)))
                // One needs room to stand, and what goes on past the top of the map has no top.
                .Where(p => p.Y > 0.01 && IsFree(line, p.Y - cellHeight / 2.0, p.Y)).OrderBy(p => p.Y)];
        }
        FindPieces();
        for (var line = 0; line < width; line++)
            foreach (var place in places[line])
            {
                reach[place.Piece] = reach.TryGetValue(place.Piece, out var r) ? (Math.Min(r.First, line), Math.Max(r.Last, line)) : (line, line);
                if (place.IsOneWay) FindWaysUp(place);
                foreach (var side in new[] { -1, 1 }) if (!GoesOn(place, side)) Leave(place, side);
            }
        FindLadders(map, ladders);
    }

    /// <summary>The walls at the map's sides that aren't counted as steps, by the cell on them.</summary>
    public List<(int X, int Y)> Borders { get; } = [];

    /// <summary>The steps up, the highest first. A platform, a ladder or a way around makes one lower, down to the highest jump that is still needed.</summary>
    /// <param name="least">Leaves out those that are this high at most.</param>
    /// <param name="onlyHighest">Whether to leave out all but the highest.</param>
    public List<Jump> Steps(double least, bool onlyHighest, Func<(int X, int Y), bool> isWanted)
    {
        var rises = ways.Values.SelectMany(w => w).Select(w => w.Rise).Where(r => r > bump).Prepend(0).Distinct().Order().ToArray();
        return Needed(steps.Select(s => (s.From, s.To, s.Rise)), cellHeight, least, onlyHighest, isWanted, s => IsBorder(s.To, s.Whole), (from, to, whole) => Least(rises, whole, most => Leads(from, to, most, most)), j => (j.From, j.To), (_, _) => false);
    }

    /// <summary>The gaps with nothing to land on below, the widest first. One with a platform over it that helps is left out, since the gaps beside that are gaps too.</summary>
    /// <param name="step">The highest step of the map in cells, which one has to be able to jump anyway.</param>
    public List<Jump> Gaps(double step, double least, bool onlyWidest, Func<(int X, int Y), bool> isWanted)
    {
        var widths = ways.Values.SelectMany(w => w).Select(w => w.Gap).Prepend(0).Distinct().Order().ToArray();
        // A gap is found from both of its sides. Two over the same columns are over the same pit.
        return Needed(gaps.Select(g => (g.From, g.To, g.Gap)), Lines * lineWidth, least, onlyWidest, isWanted, _ => false, (from, to, whole) => Least(widths, whole, most => Leads(from, to, Math.Max(most, step * cellHeight), most)), j => (Math.Min(j.From.X, j.To.X), Math.Max(j.From.X, j.To.X)), (needed, whole) => needed < whole);
    }

    List<Jump> Needed(IEnumerable<(Place From, Place To, double Size)> all, double cell, double least, bool onlyMost, Func<(int X, int Y), bool> isWanted, Func<(Place To, double Whole), bool> isLeftOut, Func<int, int, double, double> need, Func<Jump, object> same, Func<double, double, bool> isSplit)
    {
        var found = new List<Jump>();
        foreach (var (from, to, size) in all.OrderByDescending(s => s.Size))
        {
            var whole = Math.Round(size / cell, 1);
            if (whole <= least || (onlyMost && found.Count > 0 && whole < found[0].Cells)) break;
            if (!isWanted(CellOf(from)) && !isWanted(CellOf(to))) continue;
            if (isLeftOut((to, size))) { if (!Borders.Contains(CellOf(to))) Borders.Add(CellOf(to)); continue; }
            var needed = Math.Round(need(from.Piece, to.Piece, size) / cell, 1);
            if (needed <= least || needed <= 0) continue;
            if (isSplit(needed, whole) || (onlyMost && found.Count > 0 && needed < found[0].Cells)) continue;
            if (onlyMost && found.Count > 0 && needed > found[0].Cells) found.Clear();
            found.Add(new(CellOf(from), CellOf(to), needed, whole));
        }
        return [.. found.DistinctBy(same).OrderByDescending(j => j.Cells).ThenBy(j => j.From.X).ThenBy(j => j.From.Y)];
    }

    /// <summary>The cell that one stands in.</summary>
    (int X, int Y) CellOf(Place place) => (place.Line / Lines, (int)Math.Ceiling(Math.Round(place.Y / cellHeight, 3)) - 1);

    /// <summary>Whether what one gets on is a wall at the map's side: it goes to the border and is higher than wide.</summary>
    bool IsBorder(Place top, double rise) => reach[top.Piece] is var (first, last) && (first == 0 || last == width - 1) && (last - first + 1) * lineWidth < rise;

    /// <summary>The least that is enough, or the whole when nothing less is.</summary>
    static double Least(double[] sizes, double whole, Func<double, bool> isEnough)
    {
        var (low, high) = (0, Array.FindIndex(sizes, s => s >= whole) is >= 0 and var at ? at : sizes.Length);
        while (low < high)
            if ((low + high) / 2 is var middle && isEnough(sizes[middle])) high = middle;
            else low = middle + 1;
        return low < sizes.Length ? Math.Min(whole, sizes[low]) : whole;
    }

    /// <summary>Whether there is a way from one piece to another with no jump that is higher or wider.</summary>
    bool Leads(int from, int to, double rise, double gap)
    {
        var (seen, open) = (new HashSet<int> { from }, new Queue<int>([from]));
        while (open.TryDequeue(out var piece))
        {
            if (piece == to) return true;
            foreach (var way in ways.GetValueOrDefault(piece, []))
                if (way.Rise <= rise + 0.01 && way.Gap <= gap + 0.01 && seen.Add(way.To)) open.Enqueue(way.To);
        }
        return false;
    }

    /// <summary>Where an upright line goes through a convex shape.</summary>
    static (double Top, double Bottom)? Cut(CollisionShape shape, double x)
    {
        var (top, bottom) = (double.MaxValue, double.MinValue);
        for (var i = 0; i < shape.Points.Length; i++)
        {
            var (a, b) = (shape.Points[i], shape.Points[(i + 1) % shape.Points.Length]);
            if (a.X > x == b.X > x) continue;
            var y = a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
            (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
        }
        return bottom > top ? (top, bottom) : null;
    }

    static List<(double Top, double Bottom)> Joined(List<(double Top, double Bottom)> parts)
    {
        var joined = new List<(double Top, double Bottom)>();
        foreach (var part in parts.Order())
            if (joined.Count > 0 && part.Top <= joined[^1].Bottom + 0.01) joined[^1] = (joined[^1].Top, Math.Max(joined[^1].Bottom, part.Bottom));
            else joined.Add(part);
        return joined;
    }

    bool IsSolid(int line, double y) => solid[line].Any(s => s.Top - 0.01 <= y && y < s.Bottom);
    bool IsFree(int line, double top, double bottom) => !solid[line].Any(s => s.Top < bottom - 0.01 && s.Bottom > top + 0.01);

    Place? Beside(Place place, int side) => place.Line + side is var line && line >= 0 && line < width ? places[line].Where(p => Math.Abs(p.Y - place.Y) <= bump).MinBy(p => Math.Abs(p.Y - place.Y)) : null;
    bool GoesOn(Place place, int side) => Beside(place, side) != null;

    void FindPieces()
    {
        var count = 0;
        foreach (var start in places.SelectMany(p => p).Where(p => p.Piece < 0))
        {
            if (start.Piece >= 0) continue;
            var open = new Queue<Place>([start]);
            start.Piece = count;
            while (open.TryDequeue(out var place))
                foreach (var next in new[] { Beside(place, -1), Beside(place, 1) }.OfType<Place>().Where(p => p.Piece < 0))
                {
                    next.Piece = count;
                    open.Enqueue(next);
                }
            count++;
        }
        pieces = count;
    }

    int pieces;

    void AddWay(int from, int to, double rise, double gap)
    {
        if (from == to) return;
        if (!ways.TryGetValue(from, out var list)) ways[from] = list = [];
        if (list.Any(w => w.To == to && w.Rise <= rise && w.Gap <= gap)) return;
        list.RemoveAll(w => w.To == to && w.Rise >= rise && w.Gap >= gap);
        list.Add((to, rise, gap));
    }

    /// <summary>From below through a one-way platform.</summary>
    void FindWaysUp(Place platform)
    {
        foreach (var below in places[platform.Line].Where(p => p.Y > platform.Y))
        {
            if (!IsFree(platform.Line, platform.Y, below.Y)) return;
            AddWay(below.Piece, platform.Piece, below.Y - platform.Y, 0);
        }
    }

    /// <summary>Goes off the end of a piece: into a wall, down to what is below, or over a gap.</summary>
    void Leave(Place end, int side)
    {
        // Ground that is farther than the map is high is no help to get anywhere.
        var (isGap, first) = (true, end.Line + side);
        for (var line = first; line >= 0 && line < width; line += side)
        {
            var gap = Math.Abs(line - first) * lineWidth;
            if (!isGap && gap > height) return;
            if (solid[line].Cast<(double Top, double Bottom)?>().LastOrDefault(s => s!.Value.Top < end.Y - bump && s.Value.Bottom > end.Y - bump - 0.01) is var (top, _))
            {
                // A wall. One gets on it where nothing is in the way above.
                if (places[line].FirstOrDefault(p => p.Y == top) is not { } on || !IsFree(line - side, top, end.Y)) return;
                AddWay(end.Piece, on.Piece, end.Y - top, gap);
                if (isGap || line == first) steps.Add((end, on, end.Y - top));
                if (isGap && gap > 0) gaps.Add((end, on, gap));
                return;
            }
            foreach (var place in places[line].Where(p => p.Y >= end.Y - bump))
            {
                if (!IsFree(line, end.Y, place.Y)) break;
                AddWay(end.Piece, place.Piece, 0, gap);
                AddWay(place.Piece, end.Piece, Math.Max(0, place.Y - end.Y), gap);
                if (isGap && gap > 0) gaps.Add((end, place, gap));
                isGap = false;
            }
        }
    }

    /// <summary>A ladder is a piece too. One gets on and off it anywhere along it, and jumps to its lower end or from its upper one.</summary>
    void FindLadders(TmxMap map, Func<int, bool> isLadder)
    {
        for (var x = 0; x < map.Width; x++)
            for (var y = 0; y < map.Height; y++)
            {
                if (!isLadder(y * map.Width + x)) continue;
                var top = y;
                while (y + 1 < map.Height && isLadder((y + 1) * map.Width + x)) y++;
                var (from, to, piece, middle) = (top * cellHeight, (y + 1) * cellHeight, pieces++, x * Lines + Lines / 2);
                for (var line = Math.Max(0, (x - 1) * Lines); line < Math.Min(width, (x + 2) * Lines); line++)
                    foreach (var place in places[line])
                    {
                        if (place.Y > to && !IsFree(middle, to, place.Y)) continue;
                        if (place.Y < from && !IsFree(middle, place.Y, from)) continue;
                        AddWay(place.Piece, piece, Math.Max(0, place.Y - to), 0);
                        AddWay(piece, place.Piece, Math.Max(0, from - place.Y), 0);
                    }
            }
    }
}
