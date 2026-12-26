namespace TmxCli;

/// <summary>Finds the edges that a map makes by mirroring tiles, such as a bottom edge of the top edge upside down.</summary>
/// <param name="layers">The layers to look at.</param>
/// <param name="collision">The map's collision by cell. Where there is some, only tiles with it count, so that a mirrored tree says nothing about the ground.</param>
class MirroredEdges(TmxMap map, Layer[] layers, IReadOnlyList<IReadOnlyList<CollisionShape>> collision)
{
    readonly bool hasCollision = collision.Any(c => c.Count > 0);

    /// <summary>The plain tiles that are an edge somewhere with this flip, with the first place of each in words.</summary>
    /// <param name="flip">Left to right or upside down.</param>
    public Dictionary<uint, string> With(uint flip)
    {
        var found = new Dictionary<uint, string>();
        var step = flip == Gid.H ? 1 : map.Width;
        foreach (var layer in layers)
        {
            // It is an edge when there is nothing on one of its sides only, or when what is on one side of the plain tile is on the other side of the mirrored one.
            var plain = new HashSet<(uint Tile, uint Before, uint After)>();
            for (var i = 0; i < layer.Gids.Length; i++) if (Gid.FlipsOf(layer.Gids[i]) == 0 && Beside(i) is var (before, after) && before != after) plain.Add((layer.Gids[i], before, after));
            for (var i = 0; i < layer.Gids.Length; i++)
                if (Gid.FlipsOf(layer.Gids[i]) == flip && Beside(i) is var (before, after) && before != after && (before == 0 || after == 0 || plain.Contains((Gid.WithoutFlips(layer.Gids[i]), after, before))))
                    found.TryAdd(Gid.WithoutFlips(layer.Gids[i]), $"{map.TileName(layer.Gids[i])} at {i % map.Width},{i / map.Width}");

            (uint Before, uint After)? Beside(int cell)
            {
                if (layer.Gids[cell] == 0 || (hasCollision && collision[cell].Count == 0)) return null;
                var at = step == 1 ? cell % map.Width : cell / map.Width;
                if (at == 0 || at == (step == 1 ? map.Width : map.Height) - 1) return null;
                return (Gid.WithoutFlips(layer.Gids[cell - step]), Gid.WithoutFlips(layer.Gids[cell + step]));
            }
        }
        return found;
    }
}
