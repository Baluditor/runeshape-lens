namespace RuneshapeLens;

internal static class IslandPanel
{
    // Locate the blue-grey ribbon on parchment anywhere in the game client.
    // The width of the paper gives the UI scale even on a cropped screenshot.
    internal static List<Panel.Strip> Find(Size size, byte[] pixels)
    {
        int width = size.Width, height = size.Height;
        bool Ribbon(int x, int y)
        {
            int p = (y * width + x) * 4;
            int g = pixels[p + 1], b = pixels[p], r = pixels[p + 2];
            return g > 55 && g - r is >= 3 and <= 28 && b > r && g - b is >= -3 and <= 18;
        }
        int Green(int x, int y) => pixels[(y * width + x) * 4 + 1];
        for (int y = 2; y < height - 14; y += 3)
        {
            int left = -1, right = -1, hits = 0;
            for (int x = 0; x < width; x += 2)
            {
                if (Ribbon(x, y))
                {
                    if (left < 0) left = x;
                    right = x;
                    hits++;
                }
                else if (left >= 0 && x - right > 8)
                {
                    int span = right - left;
                    if (span >= 80 && hits * 3 > span && TryRows((left + right) / 2, y, span) is { Count: > 0 } rows)
                        return rows;
                    left = -1;
                    hits = 0;
                }
            }
        }
        return [];

        List<Panel.Strip>? TryRows(int cx, int y, int span)
        {
            if (cx - span * .75 < 0 || cx + span * .75 >= width) return null;
            bool IsBand(int line)
            {
                int n = 0;
                for (int i = -10; i <= 10; i++)
                    if (Ribbon(cx + i * span / 25, line)) n++;
                return n >= 13;
            }
            if (!IsBand(y)) return null;
            int top = y, bottom = y;
            while (top > 0 && y - top < span / 3 && IsBand(top - 1)) top--;
            while (bottom + 1 < height && bottom - y < span / 3 && IsBand(bottom + 1)) bottom++;
            int h = bottom - top + 1;
            if (h < span * .10 || h > span * .23) return null;
            int middle = (top + bottom) / 2;
            // Blue-grey patches in the terrain can resemble the label.
            // The real ribbon has warm parchment visible on both sides.
            foreach (int side in new[] { -1, 1 })
            {
                int warm = 0;
                for (int i = 60; i <= 74; i += 2)
                {
                    int x = cx + side * (i * span / 100);
                    int p = (middle * width + x) * 4;
                    int b = pixels[p], g = pixels[p + 1], red = pixels[p + 2];
                    if (g > 65 && red >= g && g >= b && red - b >= 5) warm++;
                }
                if (warm < 5) return null;
            }
            int Edge(int direction)
            {
                int dx = (int)(span * .60);
                while (dx < span * 1.14)
                {
                    int x = cx + direction * dx;
                    if (x < 0 || x >= width) break;
                    if (Green(x, middle) + Green(x, middle - h / 4) + Green(x, middle + h / 4) < 190) break;
                    dx++;
                }
                return cx + direction * dx;
            }
            int l = Edge(-1), r = Edge(1);
            int paper = r - l - 1;
            if (paper < span * 1.57 || paper > span * 2.12 || Math.Abs((l + r) / 2 - cx) > span * .08) return null;
            double scale = paper / 419d;
            int S(int px) => (int)Math.Round(px * scale);
            var strips = new List<Panel.Strip>();
            for (int i = 0; i < 8; i++)
            {
                int cy = middle + S(52 + 54 * i);
                int x = (l + r) / 2;
                if (cy + S(23) > height) break;
                // The paper ends before "Consumes". Sample both margins so
                // the name of the required logbook never becomes a saga.
                var light = new List<int>();
                foreach (int side in new[] { -1, 1 })
                    for (int offset = 155; offset <= 180; offset += 5)
                        for (int dy = -12; dy <= 12; dy += 6)
                            light.Add(Green(x + side * S(offset), cy + S(dy)));
                light.Sort();
                int tone = light[light.Count / 2];
                if (tone < 77 || light[light.Count / 4] < tone * .58) break;
                var band = Rectangle.FromLTRB(x - S(261), cy - S(27), x + S(261), cy + S(27));
                var text = Rectangle.FromLTRB(x - S(193), cy - S(23), x + S(193), cy + S(23));
                var background = new List<int>();
                for (int j = text.Left; j < text.Right; j += 3)
                    for (int k = text.Top; k < text.Bottom; k += 4)
                        background.Add(Green(j, k));
                background.Sort();
                strips.Add(new(band, text, background[background.Count * 3 / 4]));
            }
            return strips;
        }
    }

    internal static Bitmap Header(Bitmap image, Rectangle firstRow)
    {
        int S(int px) => (int)Math.Round(px * firstRow.Width / 522d);
        var src = new Rectangle(firstRow.Left + S(140), firstRow.Top - S(38), S(234), S(31));
        var banner = new Bitmap(540, Panel.Pitch);
        using var g = Graphics.FromImage(banner);
        g.Clear(Color.FromArgb(103, 116, 111));
        g.DrawImage(image, new Rectangle(36, 21, 468, 62), src, GraphicsUnit.Pixel);
        return banner;
    }

    // Render several sizes on a single OCR page without including ink from
    // adjacent lines. The cursive letters change shape at different scales.
    internal static Bitmap Sheet(Bitmap image, List<Panel.Strip> rows, bool contrast, bool retry = false)
    {
        var variants = new List<Panel.Strip>();
        int[] heights = retry ? [72, 56, 46, 34] : [80, 62, 50, 40];
        foreach (var row in rows)
            foreach (int height in heights)
                variants.Add(row with { OutputHeight = height });
        return Panel.Sheet(image, variants, contrast);
    }
}
