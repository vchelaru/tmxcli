using StbImageSharp;

namespace TmxCli;

/// <summary>A tileset's image, cut into its tiles.</summary>
class TilesetArt
{
    readonly ImageResult image;
    readonly int columns, margin, spacing;

    public int TileWidth { get; }
    public int TileHeight { get; }

    public TilesetArt(TsxFile file) : this(file.File, Path.GetFullPath(file.Element.First("image")!["source"]!, Path.GetDirectoryName(Path.GetFullPath(file.File))!), file.Count, file.TileWidth, file.TileHeight, file.Columns, file.Margin, file.Spacing) { }

    public TilesetArt(TilesetDetails tileset, int tileWidth, int tileHeight) : this(tileset.File, tileset.Image, tileset.Count, tileWidth, tileHeight, (int)tileset.Columns, tileset.Margin, tileset.Spacing) { }

    TilesetArt(string file, string path, uint count, int tileWidth, int tileHeight, int columns, int margin, int spacing)
    {
        image = Read(path);
        (TileWidth, TileHeight, this.columns, this.margin, this.spacing) = (tileWidth, tileHeight, columns, margin, spacing);
        var (right, bottom) = Corner(count - 1);
        if (right + TileWidth > image.Width || bottom + TileHeight > image.Height) throw new CliError($"{file}: its {count} tiles don't fit in {path}, which is {image.Width}x{image.Height}");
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
}
