namespace TmxCli;

/// <summary>The colors at the eight places of a cell, in the order of a wangid. 0 is no color, and Any a place that nothing is asked of.</summary>
readonly record struct Marks(ulong Bits)
{
    public const int Any = 255;
    public static readonly Marks AllAny = new(ulong.MaxValue);

    public int this[int place] => (int)(Bits >> place * 8 & 255);
    public Marks With(int place, int color) => new(Bits & ~(255UL << place * 8) | (ulong)color << place * 8);

    public static Marks Of(int[] wangId) => wangId.Index().Aggregate(new Marks(), (marks, w) => marks.With(w.Index, w.Item));
    public int[] ToWangId()
    {
        var marks = this;
        return [.. Enumerable.Range(0, 8).Select(i => marks[i])];
    }

    /// <summary>As the tileset command lists them, with * for any.</summary>
    public override string ToString() => $"[{string.Join(",", ToWangId().Select(c => c == Any ? "*" : $"{c}"))}]";
}

/// <param name="Choices">The tiles that come closest, to pick from. None when no tile fits.</param>
/// <param name="Never">The ids of the tiles that come closest but have the probability 0, when there are only such.</param>
record BrushFit(TileChoice[] Choices, uint[] Never);

/// <summary>The tiles of a terrain set that has colors instead of roles. Tile numbers are those of the map.</summary>
class BrushTiles
{
    const int NoWay = 1_000_000;

    readonly TmxMap map;
    /// <summary>The set's own tiles, unflipped. The places that the set's type doesn't use have no color.</summary>
    readonly Dictionary<uint, Marks> stored = [];
    /// <summary>Everything that can be painted, by its colors: the empty cell, and the tiles in each allowed form.</summary>
    readonly Dictionary<Marks, List<TileChoice>> choices = new() { [default] = [new(0, 1)] };
    readonly Dictionary<uint, Marks> seen = [];
    readonly Dictionary<(Marks Need, Marks Had), BrushFit> fits = [];
    /// <summary>The steps between two colors: 1 where a tile has both at its corners or both on its sides, else the way through others.</summary>
    readonly int[,] steps;

    /// <summary>The places that the set's type uses.</summary>
    public int[] Places { get; }
    /// <summary>The largest number of steps between two colors, at least 1.</summary>
    public int Reach { get; }

    public BrushTiles(TmxMap map, Tileset tileset, WangSet set)
    {
        this.map = map;
        Places = [.. Enumerable.Range(0, 8).Where(i => set.Type switch { "corner" => i % 2 == 1, "edge" => i % 2 == 0, _ => true })];
        var weights = tileset.Weights;
        double[] colorWeights = [1, .. set.Element.All("wangcolor").Select(c => c["probability"] is { } p ? Num.Parse(p) : 1)];
        var forms = FormsOf(tileset.Details.Element);
        foreach (var (id, wangId) in set.Tiles)
        {
            int[] used = [.. wangId.Select((c, i) => Places.Contains(i) ? c : 0)];
            if (used.Any(c => c > set.Colors.Length)) throw new CliError($"{Path.GetFileName(tileset.Details.File)}: tile {id} has a color that terrain {Text.Quote(set.Name)} lacks; mark the tile again in Tiled");
            if (used.All(c => c == 0)) continue;
            var gid = map.GidOf(tileset, id);
            stored[gid] = Marks.Of(used);
            var weight = used.Aggregate(weights.GetValueOrDefault(id, 1), (w, c) => w * colorWeights[c]);
            foreach (var form in forms)
            {
                var marks = MarksOf(gid | form);
                if (!choices.TryGetValue(marks, out var list)) choices[marks] = list = [];
                list.Add(new(gid | form, weight));
            }
        }
        if (tileset.Details.Element.First("transformations")?["preferuntransformed"] == "1")
            foreach (var list in choices.Values.Where(l => l.Any(c => Gid.FlipsOf(c.Gid) == 0))) list.RemoveAll(c => Gid.FlipsOf(c.Gid) != 0);
        steps = StepsBetween(set.Colors.Length);
        Reach = Math.Max(1, steps.Cast<int>().Where(s => s < NoWay).Max());
    }

    /// <summary>The flips that the tileset allows and all that they make together, the plain tile first.</summary>
    static uint[] FormsOf(XmlElement tileset)
    {
        var flips = WangSet.FlipsOf(tileset);
        if (tileset.First("transformations")?["rotate"] != "1") return [.. Gid.Mirrored.Where(f => (f & ~flips) == 0)];
        // A quarter turn is the diagonal flip and one of the others. Turning a mirrored tile too makes all eight.
        return flips == 0 ? [0, Gid.D | Gid.H, Gid.H | Gid.V, Gid.D | Gid.V] : [.. Gid.Mirrored, .. Gid.Mirrored.Select(f => f | Gid.D)];
    }

    int[,] StepsBetween(int colors)
    {
        var result = new int[colors + 1, colors + 1];
        for (var a = 0; a <= colors; a++)
            for (var b = 0; b <= colors; b++) result[a, b] = a == b ? 0 : NoWay;
        foreach (var marks in stored.Values)
            foreach (var a in Places)
                foreach (var b in Places)
                    if (a % 2 == b % 2 && marks[a] != marks[b]) result[marks[a], marks[b]] = 1;
        var direct = (int[,])result.Clone();
        for (var via = 0; via <= colors; via++)
            for (var a = 0; a <= colors; a++)
                for (var b = 0; b <= colors; b++) result[a, b] = Math.Min(result[a, b], result[a, via] + result[via, b]);
        // Only a tile that has both leads from a color to none.
        for (var a = 1; a <= colors; a++) result[a, 0] = result[0, a] = direct[a, 0];
        return result;
    }

    /// <summary>Whether tiles of the set have a color at corners, and whether on sides.</summary>
    public (bool Corners, bool Sides) WhereIs(int color)
    {
        return (IsAt(1), IsAt(0));

        bool IsAt(int parity) => stored.Values.Any(m => Places.Any(p => p % 2 == parity && m[p] == color));
    }

    /// <summary>Whether a cell's tile is one of the set's.</summary>
    public bool Has(uint gid) => stored.ContainsKey(Gid.WithoutFlips(gid));

    /// <summary>The colors of a cell's tile, flipped as it is. An empty cell and a tile that isn't in the set have none.</summary>
    public Marks MarksOf(uint gid)
    {
        if (seen.TryGetValue(gid, out var marks)) return marks;
        if (stored.TryGetValue(Gid.WithoutFlips(gid), out var plain)) marks = Marks.Of(WangSet.Flip(plain.ToWangId(), Gid.FlipsOf(gid)));
        return seen[gid] = marks;
    }

    /// <summary>Whether a tile with these colors has all that is needed.</summary>
    public bool Matches(Marks marks, Marks need)
    {
        foreach (var p in Places)
            if (need[p] != Marks.Any && need[p] != marks[p]) return false;
        return true;
    }

    /// <summary>The tiles with all that is needed that are the fewest steps from what the cell had at its other places.</summary>
    public BrushFit Fit(Marks need, Marks had) => fits.TryGetValue((need, had), out var fit) ? fit : fits[(need, had)] = Fit(need, had, _ => true);

    /// <param name="isAllowed">Which colors a tile can have besides.</param>
    public BrushFit Fit(Marks need, Marks had, Func<Marks, bool> isAllowed)
    {
        var least = NoWay;
        var closest = new List<TileChoice>();
        foreach (var (marks, tiles) in choices)
        {
            if (!Matches(marks, need)) continue;
            var away = 0;
            foreach (var p in Places)
                if (need[p] == Marks.Any) away += steps[had[p], marks[p]];
            if (away >= NoWay || away > least || !isAllowed(marks)) continue;
            if (away < least) closest.Clear();
            least = away;
            closest.AddRange(tiles);
        }
        TileChoice[] picked = [.. closest.Where(c => c.Weight > 0)];
        return new(picked, picked.Length > 0 ? [] : [.. closest.Select(c => map.TileOf(c.Gid).Id).Distinct().Order()]);
    }
}
