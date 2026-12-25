namespace TmxCli;

/// <summary>Draws a box of the map as one enlarged panel per tile layer, with every tile's id on it.</summary>
static class IdPanels
{
    /// <summary>Longest side of a picture. A bigger one gets shrunk when it is looked at, and the ids blur.</summary>
    const int MaxSide = 2000;
    const int TextScale = 2, LineHeight = (PixelFont.Height + 2) * TextScale, Gap = 24;
    // Beside and above a panel's cells: the y labels, and the two title lines with the x labels.
    const int Left = 3 * PixelFont.Advance * TextScale + 4, Top = 3 * LineHeight;

    static ReadOnlySpan<byte> White => [255, 255, 255, 255];
    static ReadOnlySpan<byte> Black => [0, 0, 0, 255];
    static ReadOnlySpan<byte> Magenta => [200, 0, 120, 255];
    static ReadOnlySpan<byte> Background => [40, 40, 48, 255];
    static ReadOnlySpan<byte> EmptyCell => [96, 96, 104, 255];

    /// <param name="Tilesets">Those its cells in the box use.</param>
    record Panel(Layer Layer, Tileset[] Tilesets)
    {
        public string Subtitle => (Tilesets.Length == 1 ? Tilesets[0].Name : string.Join(" ", Tilesets.Select((t, i) => $"{(char)('A' + i)}={t.Name}"))) + (Layer.Visible ? "" : ", hidden");
    }

    /// <returns>What to print.</returns>
    public static string Draw(TmxMap map, CellBox box, Layer[] layers, string path)
    {
        // Wide enough for a five-digit id.
        var scale = (int)Math.Ceiling(64.0 / Math.Min(map.TileWidth, map.TileHeight));
        var (cellWidth, cellHeight) = (map.TileWidth * scale, map.TileHeight * scale);
        var all = layers.Select(l => new Panel(l, [.. Cells().Select(c => l.Gids[c.Y * map.Width + c.X]).Where(g => g != 0).Select(g => map.TileOf(g).Tileset).Distinct().OrderBy(t => t.FirstGid)])).ToArray();
        var panels = all.Where(p => p.Tilesets.Length > 0).ToArray();
        if (panels.Length == 0) throw new CliError($"no tiles in box {box} on {string.Join(", ", layers.Select(l => Text.Quote(l.Name)))}");

        var titleWidth = panels.Max(p => Math.Max(PixelFont.Width(p.Layer.Name), PixelFont.Width(p.Subtitle))) * TextScale;
        var (columns, width, height) = Layout(box.Width, box.Height);
        if (Math.Max(width, height) > MaxSide)
        {
            var fits = Enumerable.Range(1, Math.Max(box.Width, box.Height)).LastOrDefault(n => Layout(n, n) is var l && Math.Max(l.Width, l.Height) <= MaxSide);
            throw new CliError($"box {box} on {panels.Length} layers is too big to read the ids: the picture would be {width}x{height}, over the limit of {MaxSide}x{MaxSide}. " +
                (fits > 0 ? $"With these layers a box of {fits}x{fits} fits; make it smaller or name fewer layers with --layer" : "Name fewer layers with --layer"));
        }

        var pixels = new byte[width * height * 4];
        Fill(0, 0, width, height, Background);
        var canvas = new Canvas(map, box);
        for (var i = 0; i < panels.Length; i++) DrawPanel(panels[i], Gap + i % columns * (PanelWidth(box.Width) + Gap), Gap + i / columns * (PanelHeight(box.Height) + Gap));
        Canvas.WritePng(path, pixels, width, height);

        var empty = all.Where(p => p.Tilesets.Length == 0).Select(p => Text.Quote(p.Layer.Name)).ToArray();
        return $"{width}x{height}, {columns} panels per row:\n" + string.Join("\n", panels.Select(p => $"  {Text.Quote(p.Layer.Name)} ({p.Subtitle})")) +
            (empty.Length == 0 ? "" : $"\nempty in the box: {string.Join(", ", empty)}");

        IEnumerable<(int X, int Y)> Cells() => from y in Enumerable.Range(box.Top, box.Height) from x in Enumerable.Range(box.Left, box.Width) select (x, y);

        int PanelWidth(int across) => Math.Max(Left + across * cellWidth, titleWidth);
        int PanelHeight(int down) => Top + down * cellHeight;

        // The number of columns that makes the picture's longest side shortest.
        (int Columns, int Width, int Height) Layout(int across, int down) => Enumerable.Range(1, panels.Length)
            .Select(c => (Columns: c, Width: Gap + c * (PanelWidth(across) + Gap), Height: Gap + (panels.Length + c - 1) / c * (PanelHeight(down) + Gap)))
            .MinBy(l => Math.Max(l.Width, l.Height));

        void DrawPanel(Panel panel, int left, int top)
        {
            Write(panel.Layer.Name, left, top, White, Background);
            Write(panel.Subtitle, left, top + LineHeight, White, Background);
            Array.Clear(canvas.Pixels);
            canvas.Draw(panel.Layer, solid: true);
            var art = canvas.Enlarge(scale);
            var (cellsLeft, cellsTop) = (left + Left, top + Top);
            for (var x = box.Left; x < box.Right; x++) Write($"{x}", cellsLeft + (x - box.Left) * cellWidth + (cellWidth - PixelFont.Width($"{x}") * TextScale) / 2, cellsTop - LineHeight, White, Background);
            for (var y = box.Top; y < box.Bottom; y++) Write($"{y}", cellsLeft - 4 - PixelFont.Width($"{y}") * TextScale, cellsTop + (y - box.Top) * cellHeight + (cellHeight - PixelFont.Height * TextScale) / 2, White, Background);
            foreach (var (x, y) in Cells())
            {
                var (cellX, cellY) = ((x - box.Left) * cellWidth, (y - box.Top) * cellHeight);
                // A pixel of background is left between cells.
                Fill(cellsLeft + cellX, cellsTop + cellY, cellWidth - 1, cellHeight - 1, EmptyCell);
                if (panel.Layer.Gids[y * map.Width + x] is not (not 0 and var gid)) continue;
                for (var j = cellY; j < cellY + cellHeight - 1; j++)
                    for (var i = cellX; i < cellX + cellWidth - 1; i++)
                    {
                        var pixel = art.AsSpan((j * box.Width * cellWidth + i) * 4, 4);
                        var target = pixels.AsSpan(((cellsTop + j) * width + cellsLeft + i) * 4, 3);
                        for (var c = 0; c < 3; c++) target[c] = (byte)((pixel[c] * pixel[3] + target[c] * (255 - pixel[3])) / 255);
                    }
                var (tileset, id) = map.TileOf(gid);
                var bottom = cellsTop + cellY + cellHeight - 3 - PixelFont.Height * TextScale;
                Write($"{id}", cellsLeft + cellX + 2, cellsTop + cellY + 2, White, Black);
                if (Gid.FlipLetters(gid) is not "" and var flips) Write(flips, cellsLeft + cellX + 2, bottom, White, Black);
                if (panel.Tilesets.Length > 1)
                    Write($"{(char)('A' + Array.IndexOf(panel.Tilesets, tileset))}", cellsLeft + cellX + cellWidth - 3 - PixelFont.Width("A") * TextScale, bottom, White, Magenta);
            }
        }

        // Text on a plate that sticks out by two pixels.
        void Write(string text, int left, int top, ReadOnlySpan<byte> ink, ReadOnlySpan<byte> plate)
        {
            Fill(left - 2, top - 2, PixelFont.Width(text) * TextScale + 4, PixelFont.Height * TextScale + 4, plate);
            for (var y = 0; y < PixelFont.Height; y++)
                for (var x = 0; x < PixelFont.Width(text); x++)
                    if (PixelFont.IsInk(text, x, y)) Fill(left + x * TextScale, top + y * TextScale, TextScale, TextScale, ink);
        }

        void Fill(int left, int top, int w, int h, ReadOnlySpan<byte> color)
        {
            for (var y = top; y < top + h; y++)
                for (var x = left; x < left + w; x++) color.CopyTo(pixels.AsSpan((y * width + x) * 4));
        }
    }
}
