namespace TmxCli;

/// <summary>A picture that several titled pictures are placed on.</summary>
class Sheet
{
    public static ReadOnlySpan<byte> White => [255, 255, 255, 255];
    public static ReadOnlySpan<byte> Background => [40, 40, 48, 255];

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public Sheet(int width, int height)
    {
        if ((long)width * height * 4 > 1_000_000_000) throw new CliError($"the picture would be {width}x{height}, which is too big; use a smaller --box or --scale");
        (Width, Height, Pixels) = (width, height, new byte[width * height * 4]);
        Fill(0, 0, width, height, Background);
    }

    /// <summary>Places equal pictures in rows, with the number of columns that makes the sheet's longest side shortest.</summary>
    public static (int Columns, int Width, int Height) Arrange(int count, int width, int height, int gap) => Enumerable.Range(1, count)
        .Select(c => (Columns: c, Width: gap + c * (width + gap), Height: gap + (count + c - 1) / c * (height + gap)))
        .MinBy(l => Math.Max(l.Width, l.Height));

    public void Fill(int left, int top, int width, int height, ReadOnlySpan<byte> color)
    {
        for (var y = top; y < top + height; y++)
            for (var x = left; x < left + width; x++) color.CopyTo(Pixels.AsSpan((y * Width + x) * 4));
    }

    /// <summary>Text on a plate that sticks out by two pixels.</summary>
    public void Write(string text, int left, int top, int scale, ReadOnlySpan<byte> ink, ReadOnlySpan<byte> plate)
    {
        Fill(left - 2, top - 2, PixelFont.Width(text) * scale + 4, PixelFont.Height * scale + 4, plate);
        for (var y = 0; y < PixelFont.FullHeight; y++)
            for (var x = 0; x < PixelFont.Width(text); x++)
                if (PixelFont.IsInk(text, x, y)) Fill(left + x * scale, top + y * scale, scale, scale, ink);
    }

    /// <summary>Draws an RGBA pixel over what is there.</summary>
    public void Blend(int x, int y, ReadOnlySpan<byte> pixel)
    {
        var target = Pixels.AsSpan((y * Width + x) * 4, 3);
        for (var c = 0; c < 3; c++) target[c] = (byte)((pixel[c] * pixel[3] + target[c] * (255 - pixel[3])) / 255);
    }
}
