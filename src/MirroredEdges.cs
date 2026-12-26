namespace TmxCli;

/// <summary>Finds out whether a map makes edges by mirroring tiles, such as a bottom edge of the top edge upside down.</summary>
static class MirroredEdges
{
    /// <param name="layers">The layers to look at.</param>
    /// <param name="collision">The map's collision by cell. Where there is some, only tiles with it count, so that a mirrored tree says nothing about the ground.</param>
    /// <returns>The flips that it uses for that and the first place of each in words, or null when it uses none.</returns>
    public static (uint[] Flips, string Reason)? In(TmxMap map, Layer[] layers, IReadOnlyList<IReadOnlyList<CollisionShape>> collision)
    {
        var hasCollision = collision.Any(c => c.Count > 0);
        var found = new List<(uint Flip, string Place)>();
        foreach (var (flip, step) in new[] { (Gid.H, 1), (Gid.V, map.Width) })
            if (layers.Select(l => PlaceOf(l, flip, step)).FirstOrDefault(p => p != null) is { } place) found.Add((flip, place));
        if (found.Count == 0) return null;
        uint[] flips = [.. found.Select(f => f.Flip), .. found.Count == 2 ? [Gid.H | Gid.V] : Array.Empty<uint>()];
        return (flips, $"as the map has {string.Join(" and ", found.Select(f => f.Place))}");

        // It is an edge when there is nothing on one of its sides only, or when what is on one side of the plain tile is on the other side of the mirrored one.
        string? PlaceOf(Layer layer, uint flip, int step)
        {
            var plain = new HashSet<(uint Tile, uint Before, uint After)>();
            for (var i = 0; i < layer.Gids.Length; i++) if (Gid.FlipsOf(layer.Gids[i]) == 0 && Beside(i) is var (before, after) && before != after) plain.Add((layer.Gids[i], before, after));
            for (var i = 0; i < layer.Gids.Length; i++)
                if (Gid.FlipsOf(layer.Gids[i]) == flip && Beside(i) is var (before, after) && before != after && (before == 0 || after == 0 || plain.Contains((Gid.WithoutFlips(layer.Gids[i]), after, before)))) return $"{map.TileName(layer.Gids[i])} at {i % map.Width},{i / map.Width}";
            return null;

            (uint Before, uint After)? Beside(int cell)
            {
                if (layer.Gids[cell] == 0 || (hasCollision && collision[cell].Count == 0)) return null;
                var at = step == 1 ? cell % map.Width : cell / map.Width;
                if (at == 0 || at == (step == 1 ? map.Width : map.Height) - 1) return null;
                return (Gid.WithoutFlips(layer.Gids[cell - step]), Gid.WithoutFlips(layer.Gids[cell + step]));
            }
        }
    }
}
