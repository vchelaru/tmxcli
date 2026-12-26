namespace TmxCli;

/// <summary>
/// A tile's place in a terrain: the sides where the terrain ends, and the corners where only the cell diagonally across is outside it.
/// Written "fill", "top", "top-left", "inner-top-left" or "top+inner-bottom-left".
/// </summary>
/// <param name="Inner">Bits by the corner's index in a wangid: 1 top right, 3 bottom right, 5 bottom left, 7 top left.</param>
record struct TerrainRole(Sides Open, int Inner)
{
    /// <summary>In the order a wangid lists them: from the top, clockwise. Every second is a corner.</summary>
    static readonly (int X, int Y)[] Directions = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];
    static readonly Sides[] SideAt = [Sides.Top, Sides.None, Sides.Right, Sides.None, Sides.Bottom, Sides.None, Sides.Left, Sides.None];
    static readonly (string Name, Sides Side)[] SideNames = [("top", Sides.Top), ("bottom", Sides.Bottom), ("left", Sides.Left), ("right", Sides.Right)];
    static readonly (string Name, int Index)[] CornerNames = [("top-left", 7), ("top-right", 1), ("bottom-left", 5), ("bottom-right", 3)];

    public const string Syntax = "fill, top, bottom, left, right or a combination such as top-left or left-right for the sides where the terrain ends, inner-top-left and the like for a corner where only the diagonal cell is outside, or both joined with +";

    /// <summary>The roles that a terrain of any size at least two cells wide and high needs.</summary>
    public static IEnumerable<TerrainRole> Usual =>
        new[] { "fill", "top", "bottom", "left", "right", "top-left", "top-right", "bottom-left", "bottom-right", "inner-top-left", "inner-top-right", "inner-bottom-left", "inner-bottom-right" }.Select(Parse);

    public static TerrainRole Parse(string text)
    {
        var role = new TerrainRole();
        if (text == "fill") return role;
        foreach (var part in text.Split('+'))
            if (part.StartsWith("inner-", StringComparison.Ordinal) && CornerNames.FirstOrDefault(c => c.Name == part[6..] || c.Name == string.Join("-", part[6..].Split('-').Reverse())) is { Name: not null } corner) role.Inner |= 1 << corner.Index;
            else
                foreach (var word in part.Split('-'))
                    role.Open |= SideNames.FirstOrDefault(s => s.Name == word) is { Name: not null } side ? side.Side : throw new CliError($"unknown role {text}; a role is {Syntax}");
        if (role != From(role.Reaches)) throw new CliError($"role {text}: an inner corner needs the terrain to go on at both sides next to it");
        return role;
    }

    public override readonly string ToString()
    {
        var (open, inner) = (Open, Inner);
        string[] parts = [string.Join("-", SideNames.Where(s => open.HasFlag(s.Side)).Select(s => s.Name)), .. CornerNames.Where(c => (inner >> c.Index & 1) != 0).Select(c => "inner-" + c.Name)];
        return string.Join("+", parts.Where(p => p != "")) is { Length: > 0 } name ? name : "fill";
    }

    /// <summary>Whether the terrain goes on in a direction of the wangid.</summary>
    public readonly bool Reaches(int index) => index % 2 == 0
        ? !Open.HasFlag(SideAt[index])
        : Reaches(index - 1) && Reaches((index + 1) % 8) && (Inner >> index & 1) == 0;

    /// <summary>The role of a cell by which of the eight cells around it are terrain. A diagonal one counts only between two sides that are.</summary>
    public static TerrainRole From(Func<int, bool> isTerrain)
    {
        var role = new TerrainRole();
        for (var i = 0; i < 8; i += 2) if (!isTerrain(i)) role.Open |= SideAt[i];
        for (var i = 1; i < 8; i += 2) if (isTerrain(i - 1) && isTerrain((i + 1) % 8) && !isTerrain(i)) role.Inner |= 1 << i;
        return role;
    }

    public static (int X, int Y) Direction(int index) => Directions[index];

    public readonly int[] WangId(int color)
    {
        var role = this;
        return [.. Enumerable.Range(0, 8).Select(i => role.Reaches(i) ? color : 0)];
    }

    /// <summary>The role of the mirrored tile.</summary>
    public readonly TerrainRole Flip(uint flips) => Of(WangSet.Flip(WangId(1), flips), 1)!.Value;

    /// <summary>Null when the wangid isn't one that <see cref="WangId"/> makes for the color.</summary>
    public static TerrainRole? Of(int[] wangId, int color)
    {
        var role = From(i => wangId[i] == color);
        return role.WangId(color).SequenceEqual(wangId) ? role : null;
    }
}
