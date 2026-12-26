namespace TmxCli;

/// <summary>A frame around a picture of a box of the map with the numbers of its columns and rows, and lines over it every few cells.</summary>
class Grid(TmxMap map, CellBox box, int scale)
{
    const int LineEvery = 5, Tick = 4;

    readonly int textScale = Math.Max(2, scale);
    readonly int cellWidth = map.TileWidth * scale, cellHeight = map.TileHeight * scale;

    int Left => PixelFont.Width($"{box.Bottom - 1}") * textScale + 4 + Tick;
    int Top => PixelFont.Height * textScale + 4 + Tick;
    int Step(int most, int size) => new[] { 1, LineEvery, 10, 20, 50, 100 }.FirstOrDefault(s => s * size >= most, 100);
    int ColumnStep => Step(PixelFont.Width($"{box.Right - 1}") * textScale + 4, cellWidth);
    int RowStep => Step(PixelFont.Height * textScale + 4, cellHeight);

    public (byte[] Pixels, int Width, int Height) Frame(byte[] picture, int width, int height)
    {
        var sheet = new Sheet(width + Left * 2, height + Top * 2);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) sheet.Blend(Left + x, Top + y, picture.AsSpan((y * width + x) * 4, 4));
        for (var column = box.Left; column < box.Right; column++)
        {
            var x = Left + (column - box.Left) * cellWidth;
            if (column % ColumnStep == 0)
                foreach (var top in new[] { 2, Top + height + Tick + 2 }) Write($"{column}", x + (cellWidth - PixelFont.Width($"{column}") * textScale) / 2, top);
            foreach (var top in new[] { Top - Tick, Top + height }) sheet.Fill(x, top, 1, Tick, Sheet.White);
            if (column % Math.Max(LineEvery, ColumnStep) == 0 && column > box.Left)
                for (var y = 0; y < height; y++) Dash(x, Top + y, y);
        }
        for (var row = box.Top; row < box.Bottom; row++)
        {
            var y = Top + (row - box.Top) * cellHeight;
            var text = $"{row}";
            if (row % RowStep == 0)
                foreach (var left in new[] { Left - Tick - 2 - PixelFont.Width(text) * textScale, Left + width + Tick + 2 }) Write(text, left, y + (cellHeight - PixelFont.Height * textScale) / 2);
            foreach (var left in new[] { Left - Tick, Left + width }) sheet.Fill(left, y, Tick, 1, Sheet.White);
            if (row % Math.Max(LineEvery, RowStep) == 0 && row > box.Top)
                for (var x = 0; x < width; x++) Dash(Left + x, y, x);
        }
        return (sheet.Pixels, sheet.Width, sheet.Height);

        // Numbers at the ends of a narrow picture can be wider than their cell.
        void Write(string text, int left, int top) => sheet.Write(text, Math.Clamp(left, 2, sheet.Width - PixelFont.Width(text) * textScale - 2), Math.Clamp(top, 2, sheet.Height - PixelFont.Height * textScale - 2), textScale, Sheet.White, Sheet.Background);

        // Light and dark by turns, to show on any art.
        void Dash(int x, int y, int along) => sheet.Blend(x, y, along / 4 % 2 == 0 ? [255, 255, 255, 170] : [0, 0, 0, 170]);
    }

    /// <summary>What to print.</summary>
    public string Describe() => $"grid: a line every {Lines(ColumnStep)} columns and {Lines(RowStep)} rows, at the left and top of the numbered cell";

    static int Lines(int step) => Math.Max(LineEvery, step);
}
