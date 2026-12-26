using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using StbImageSharp;
using StbImageWriteSharp;

namespace TmxCli.Tests;

/// <summary>
/// Copies of the maps in Content, and small maps written by hand without the tool's own encoder.
/// Maps are only ever edited in a temp folder that mirrors it, so their tileset paths resolve.
/// </summary>
static class TestFiles
{
    public const uint H = 0x80000000, V = 0x40000000, D = 0x20000000;

    static readonly string Root = Directory.CreateTempSubdirectory("tmxcli-").FullName;
    static readonly string Content = Path.Combine(Root, "Content");
    static readonly string Small = Path.Combine(Root, "small");
    static int count;

    /// <summary>The sample maps, relative to Content.</summary>
    public static readonly string[] SampleMaps;

    static TestFiles()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(Root, recursive: true);

        var source = Path.Combine(AppContext.BaseDirectory, "Content");
        SampleMaps = [.. Directory.GetFiles(source, "*.tmx", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(source, f)).Order()];
        foreach (var file in SampleMaps.Concat(new[] { "*.tsx", "*.png" }.SelectMany(p => Directory.GetFiles(source, p)).Select(f => Path.GetRelativePath(source, f))))
        {
            var copy = Path.Combine(Content, file);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(Path.Combine(source, file), copy);
        }

        Directory.CreateDirectory(Small);
        File.WriteAllText(Path.Combine(Small, "one.tsx"), Tsx("""<tile id="0" type="Solid"/><tile id="1" type="Solid"/><tile id="2" type="Door"/>"""));
        File.WriteAllText(Path.Combine(Small, "two.tsx"), Tsx("""<tile id="3"><animation><frame tileid="1" duration="9"/><frame tileid="3" duration="9"/></animation></tile>"""));
        // Pixel i has the gray value i.
        var art = Enumerable.Range(0, 16).SelectMany(i => new[] { (byte)i, (byte)i, (byte)i, (byte)255 }).ToArray();
        using var png = File.Create(Path.Combine(Small, "art.png"));
        new ImageWriter().WritePng(art, 4, 4, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, png);

        static string Tsx(string tiles) =>
            $"""<tileset name="x" tilewidth="2" tileheight="2" tilecount="4" columns="2"><image source="art.png" width="4" height="4"/>{tiles}</tileset>""";
    }

    /// <summary>The sample tilesets.</summary>
    public static string[] SampleTilesets => Directory.GetFiles(Content, "*.tsx");
    public static string SampleMap(string file) => Path.Combine(Content, file);
    public static string Level(string name) => SampleMap(SampleMaps.Single(m => Path.GetFileName(m) == name + ".tmx"));
    /// <summary>A new path next to another file.</summary>
    public static string NewPath(string beside, string extension = ".tmx") =>
        Path.Combine(Path.GetDirectoryName(beside)!, $"out{Interlocked.Increment(ref count)}{extension}");
    public static string NewSmallPath(string extension = ".tmx") => NewPath(Path.Combine(Small, "x"), extension);
    public static string SmallTileset => Path.Combine(Small, "one.tsx");
    public static string FolderWithoutTilesets => Root;

    /// <summary>The file with one char per byte.</summary>
    public static string Bytes(string file) => Encoding.Latin1.GetString(File.ReadAllBytes(file));

    public static string Write(string latin1, string extension = ".tmx")
    {
        var file = NewSmallPath(extension);
        File.WriteAllBytes(file, Encoding.Latin1.GetBytes(latin1));
        return file;
    }

    /// <summary>A 3x2 map of 2x2 pixel tiles. The first tileset's firstgid is 1, the second's 5.</summary>
    public static string MapXml(string content, string tilesets = "one two", string attributes = "orientation=\"orthogonal\" infinite=\"0\"") =>
        $"<?xml version=\"1.0\"?>\r\n<map {attributes} width=\"3\" height=\"2\" tilewidth=\"2\" tileheight=\"2\" nextlayerid=\"4\">\r\n" +
        string.Concat(tilesets.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((t, i) => $" <tileset firstgid=\"{1 + i * 4}\" source=\"{t}.tsx\"/>\r\n")) +
        content + "</map>\r\n";

    public static string LayerXml(string name, uint[] gids, string attributes = "", int id = 1) =>
        $" <layer id=\"{id}\" name=\"{name}\" width=\"3\" height=\"2\"{attributes}>\r\n  <data encoding=\"base64\" compression=\"gzip\">\r\n   {Encode(gids)}\r\n  </data>\r\n </layer>\r\n";

    /// <summary>A layer as Tiled writes it in CSV: the rows and the closing tag start at the left edge.</summary>
    public static string CsvLayerXml(string name, string rows, int id = 1) =>
        $" <layer id=\"{id}\" name=\"{name}\" width=\"3\" height=\"2\">\r\n  <data encoding=\"csv\">\r\n{rows}\r\n</data>\r\n </layer>\r\n";

    public static string SmallMap(string layer, params uint[] gids) => Write(MapXml(LayerXml(layer, gids)));

    static string Encode(uint[] gids)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionMode.Compress)) foreach (var gid in gids) gzip.Write(BitConverter.GetBytes(gid));
        return Convert.ToBase64String(output.ToArray());
    }

    /// <summary>A layer's cells, decoded without the tool.</summary>
    public static uint[] Gids(string file, string layer)
    {
        var data = Regex.Match(Bytes(file), $"name=\"{layer}\"[\\s\\S]*?<data[^>]*>([^<]*)<").Groups[1].Value;
        var raw = new MemoryStream();
        using (var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(data)), CompressionMode.Decompress)) gzip.CopyTo(raw);
        return [.. raw.ToArray().Chunk(4).Select(b => BitConverter.ToUInt32(b))];
    }

    /// <summary>A new PNG next to the small maps.</summary>
    /// <param name="color">0xRRGGBBAA by x and y.</param>
    public static string Png(int width, int height, Func<int, int, uint> color)
    {
        var data = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++) System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(i * 4), color(i % width, i / width));
        var file = NewSmallPath(".png");
        using var png = File.Create(file);
        new ImageWriter().WritePng(data, width, height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, png);
        return file;
    }

    public static ImageResult ReadPng(string file) => ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
}
