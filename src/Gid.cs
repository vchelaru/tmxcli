namespace TmxCli;

/// <summary>A cell's value: a tile number across all of the map's tilesets, with Tiled's flip bits on top. 0 is empty.</summary>
static class Gid
{
    public const uint H = 0x80000000, V = 0x40000000, D = 0x20000000;
    const uint Flips = H | V | D;

    public static uint WithoutFlips(uint gid) => gid & ~Flips;
    public static uint FlipsOf(uint gid) => gid & Flips;
    public static string FlipLetters(uint gid) => ((gid & H) != 0 ? "H" : "") + ((gid & V) != 0 ? "V" : "") + ((gid & D) != 0 ? "D" : "");
}
