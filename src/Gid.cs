namespace TmxCli;

/// <summary>A cell's value: a tile number across all of the map's tilesets, with Tiled's flip bits on top. 0 is empty.</summary>
static class Gid
{
    public const uint H = 0x80000000, V = 0x40000000, D = 0x20000000;
    const uint Flips = H | V | D;

    public static uint WithoutFlips(uint gid) => gid & ~Flips;
    public static uint FlipsOf(uint gid) => gid & Flips;
    /// <summary>The ways to mirror a tile: not at all, H, V and both.</summary>
    public static readonly uint[] Mirrored = [0, H, V, H | V];

    /// <summary>A tile of a tileset by its id, mirrored or not: "142" or "142/H".</summary>
    public static string TileText(uint tile) => FlipsOf(tile) == 0 ? $"{tile}" : $"{WithoutFlips(tile)}/{FlipLetters(tile)}";
    public static string TileText(IEnumerable<uint> tiles) => string.Join(",", tiles.Select(TileText));

    public static string FlipLetters(uint gid) => ((gid & H) != 0 ? "H" : "") + ((gid & V) != 0 ? "V" : "") + ((gid & D) != 0 ? "D" : "");
}
