using StbImageSharp;

namespace TmxCli;

/// <summary>A tileset's image, cut into its tiles.</summary>
class TilesetArt
{
    /// <summary>A pixel with less than this counts as empty.</summary>
    const byte VisibleAlpha = 128;

    readonly ImageResult image;
    readonly int columns, margin, spacing;

    public int TileWidth { get; }
    public int TileHeight { get; }

    public TilesetArt(TsxFile file)
    {
        var path = Path.GetFullPath(file.Element.First("image")!["source"]!, Path.GetDirectoryName(Path.GetFullPath(file.File))!);
        image = Read(path);
        (TileWidth, TileHeight, columns, margin, spacing) = (file.TileWidth, file.TileHeight, file.Columns, file.Margin, file.Spacing);
        var (right, bottom) = Corner(file.Count - 1);
        if (right + TileWidth > image.Width || bottom + TileHeight > image.Height) throw new CliError($"{file.File}: its {file.Count} tiles don't fit in {path}, which is {image.Width}x{image.Height}");
    }

    public static ImageResult Read(string path)
    {
        if (!File.Exists(path)) throw new CliError($"image not found: {path}");
        try { return ImageResult.FromMemory(File.ReadAllBytes(path), ColorComponents.RedGreenBlueAlpha); }
        catch (InvalidOperationException) { throw new CliError($"{path}: not an image this tool can read; it takes PNG"); }
    }

    (int X, int Y) Corner(uint id) => (margin + (int)(id % columns) * (TileWidth + spacing), margin + (int)(id / columns) * (TileHeight + spacing));

    /// <summary>A pixel's RGBA.</summary>
    public ReadOnlySpan<byte> Pixel(uint id, int x, int y)
    {
        var (left, top) = Corner(id);
        return image.Data.AsSpan(((top + y) * image.Width + left + x) * 4, 4);
    }

    public bool IsVisible(uint id, int x, int y) => Pixel(id, x, y)[3] >= VisibleAlpha;

    /// <summary>The pixel's color without its alpha, or null where it is empty.</summary>
    public int? Color(uint id, int x, int y) => Pixel(id, x, y) is var p && p[3] >= VisibleAlpha ? p[0] << 16 | p[1] << 8 | p[2] : null;
}
