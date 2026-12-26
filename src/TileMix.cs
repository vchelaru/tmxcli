namespace TmxCli;

/// <summary>
/// Which tiles an example or a map mixes for a role, how often, and what is beside each. A tile that is never beside the plain one at a side,
/// such as the left half of a wide stone, is a part of something and only goes where it was seen.
/// </summary>
class TileMix
{
    /// <summary>What a place that was never seen counts. Not nothing, since a cell between two others may have to take it.</summary>
    const double Never = 1e-9;

    readonly Dictionary<TerrainRole, Dictionary<uint, int>> counts = [];
    /// <summary>By role, tile and side: the tiles of the same role there, and what else was there.</summary>
    readonly Dictionary<(TerrainRole Role, uint Gid, int Side), (Dictionary<uint, int> Same, HashSet<uint> Other)> beside = [];
    readonly List<(TerrainRole Role, uint Gid, (uint Gid, bool IsSame)?[] Beside)> seen = [];

    /// <param name="around">What is above, to the right, below and to the left, and whether it has the same role. Null past the map.</param>
    public void See(TerrainRole role, uint gid, (uint Gid, bool IsSame)?[] around)
    {
        seen.Add((role, gid, around));
        if (!counts.TryGetValue(role, out var tiles)) counts[role] = tiles = [];
        tiles[gid] = tiles.GetValueOrDefault(gid) + 1;
        for (var i = 0; i < 4; i++)
        {
            if (around[i] is not var (next, isSame)) continue;
            if (!beside.TryGetValue((role, gid, i * 2), out var known)) beside[(role, gid, i * 2)] = known = ([], []);
            if (isSame) known.Same[next] = known.Same.GetValueOrDefault(next) + 1;
            else known.Other.Add(next);
        }
    }

    /// <summary>What another has seen, with everything mirrored.</summary>
    /// <param name="isUsed">Whether a mirrored tile is used for a role.</param>
    public void SeeMirrored(TileMix plain, uint flip, Func<TerrainRole, uint, bool> isUsed)
    {
        foreach (var (role, gid, around) in plain.seen)
        {
            if (!isUsed(role.Flip(flip), gid ^ flip)) continue;
            var mirrored = new (uint, bool)?[4];
            for (var i = 0; i < 4; i++) mirrored[TerrainTiles.MirroredSide(i * 2, flip) / 2] = around[i] is var (next, isSame) ? (next == 0 ? 0 : next ^ flip, isSame) : null;
            See(role.Flip(flip), gid ^ flip, mirrored);
        }
    }

    public bool Mixes(TerrainRole role) => counts.TryGetValue(role, out var tiles) && tiles.Count > 1;

    public int CountOf(TerrainRole role, uint gid) => counts.TryGetValue(role, out var tiles) ? tiles.GetValueOrDefault(gid) : 0;

    /// <summary>Every tile as often as it was seen.</summary>
    public IEnumerable<uint> All(TerrainRole role) => counts[role].SelectMany(t => Enumerable.Repeat(t.Key, t.Value));

    uint Plain(TerrainRole role) => counts[role].OrderByDescending(t => t.Value).ThenBy(t => t.Key).First().Key;

    public double Share(TerrainRole role, uint gid) => Math.Max(Never, CountOf(role, gid) / (double)counts[role].Values.Sum());

    /// <summary>Whether a tile can have any other tile at a side that can have it.</summary>
    public bool IsFree(TerrainRole role, uint gid, int side) => !beside.TryGetValue((role, gid, side), out var known) || known.Same.Count == 0 || known.Same.ContainsKey(Plain(role));

    /// <summary>How likely a tile is the one at a side of another with the same role.</summary>
    public double Beside(TerrainRole role, uint gid, int side, uint next)
    {
        var same = beside.TryGetValue((role, gid, side), out var known) ? known.Same : [];
        var isFree = IsFree(role, gid, side);
        // Where the example shows little of what is there, how common a tile is counts more.
        var any = isFree && IsFree(role, next, (side + 4) % 8) ? Share(role, next) : 0;
        return Math.Max(Never, (same.GetValueOrDefault(next) + any) / (same.Values.Sum() + (isFree ? 1 : 0)));
    }

    /// <summary>Whether something with another role can be at a side of a tile: 1, or nearly 0.</summary>
    public double Ends(TerrainRole role, uint gid, int side, uint other) => IsFree(role, gid, side) || beside[(role, gid, side)].Other.Contains(other) ? 1 : Never;

    /// <summary>Whether a tile is a part of something that has none of these at a side.</summary>
    public bool IsCut(TerrainRole role, uint gid, int side, IEnumerable<uint> next) => CountOf(role, gid) > 0 && !IsFree(role, gid, side) && !next.Any(beside[(role, gid, side)].Same.ContainsKey);
}

/// <summary>What a cell takes its tile from.</summary>
record MixRole(TileMix Mix, TerrainRole Role);

/// <summary>Gives cells tiles in the order that an example has them, so that shares and runs are like there.</summary>
static class TileMixer
{
    /// <param name="open">The cells to fill, with the tiles that fit each.</param>
    /// <param name="beside">What is at a side of a cell that isn't one of them, and what that takes its tile from. Null where it doesn't matter.</param>
    public static Dictionary<int, uint> Fill(int width, IReadOnlyDictionary<int, (MixRole From, uint[] Gids)> open, Func<int, int, (uint Gid, MixRole? From)?> beside)
    {
        var result = new Dictionary<int, uint>();
        int[] cells = [.. open.Keys.Order()];
        for (var from = 0; from < cells.Length;)
        {
            var to = from + 1;
            while (to < cells.Length && cells[to] == cells[to - 1] + 1 && cells[to] % width != 0) to++;
            FillRun(cells[from..to]);
            from = to;
        }
        return result;

        // Each tile depends on the one before it. How well the rest of the run can go on after each is known first, so nothing is begun that has no room.
        void FillRun(int[] run)
        {
            var own = run.Select((cell, i) => open[cell].Gids.Select(g => Fit(cell, g, 0) * Fit(cell, g, 4) * (i == 0 ? Fit(cell, g, 6) * Share(cell, g) : 1) * (i == run.Length - 1 ? Fit(cell, g, 2) : 1)).ToArray()).ToArray();
            var rest = new double[run.Length][];
            rest[^1] = [.. own[^1].Select(_ => 1.0)];
            for (var i = run.Length - 2; i >= 0; i--)
            {
                rest[i] = [.. open[run[i]].Gids.Select(a => open[run[i + 1]].Gids.Select((b, n) => After(run[i], a, b) * own[i + 1][n] * rest[i + 1][n]).Sum())];
                var most = rest[i].Max();
                for (var n = 0; n < rest[i].Length; n++) rest[i][n] /= most;
            }
            for (var i = 0; i < run.Length; i++)
            {
                var gids = open[run[i]].Gids;
                result[run[i]] = gids[Pick([.. gids.Select((g, n) => own[i][n] * rest[i][n] * (i == 0 ? 1 : After(run[i - 1], result[run[i - 1]], g)))], run[i], width)];
            }
        }

        double Share(int cell, uint gid) => open[cell].From is var (mix, role) ? mix.Share(role, gid) : 0;

        double After(int cell, uint gid, uint next) => (open[cell].From, open[cell + 1].From) is var (a, b) && a == b ? a.Mix.Beside(a.Role, gid, 2, next)
            : a.Mix.Ends(a.Role, gid, 2, next) * b.Mix.Ends(b.Role, next, 6, gid) * b.Mix.Share(b.Role, next);

        // How well a tile goes with what is at a side already.
        double Fit(int cell, uint gid, int side)
        {
            var from = open[cell].From;
            var next = cell + (side == 0 ? -width : side == 4 ? width : side == 2 ? 1 : -1);
            var isOpen = side is 0 or 4 && open.ContainsKey(next);
            // The row below comes later.
            if (isOpen && side == 4) return open[next].From == from ? 1 : from.Mix.Ends(from.Role, gid, side, 0);
            if ((isOpen ? (result[next], open[next].From) : beside(cell, side)) is not var (other, its)) return 1;
            return its == from && from.Mix.CountOf(from.Role, other) > 0 ? from.Mix.Beside(from.Role, other, (side + 4) % 8, gid) / from.Mix.Share(from.Role, gid) : from.Mix.Ends(from.Role, gid, side, other);
        }
    }

    /// <summary>Picks by weight. The same cell always gets the same one for the same weights.</summary>
    public static int Pick(double[] weights, int cell, int width)
    {
        var hash = (ulong)(cell % width) * 0x9E3779B97F4A7C15 ^ (ulong)(cell / width) * 0xC2B2AE3D27D4EB4F;
        hash = (hash ^ hash >> 30) * 0xBF58476D1CE4E5B9;
        hash = (hash ^ hash >> 27) * 0x94D049BB133111EB;
        var at = ((hash ^ hash >> 31) >> 11) / (double)(1UL << 53) * weights.Sum();
        for (var i = 0; i < weights.Length; i++)
            if ((at -= weights[i]) < 0) return i;
        return 0;
    }
}
