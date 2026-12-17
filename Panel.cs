using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RuneshapeLens;

// Work from the lower rule on each parchment strip. Text sits just above that
// rule even when the rune icons occupy a separate line.
internal static class Panel
{
    internal record Strip(Rectangle Band, Rectangle Text, int Paper, int OutputHeight = 80);
    private record Edge(int Left, int Right, int Y, int Votes)
    {
        public int Width => Right - Left;
    }

    private static IEnumerable<Edge> Edges(byte[] pixels, int width, int height)
    {
        var candidates = new List<Edge>();
        foreach (int step in new[] { 2, 4, 7 })
        {
            for (int y = step; y < height - step; y++)
            {
                int top = (y - step) * width * 4 + 1, bottom = (y + step) * width * 4 + 1;
                int left = -1, last = -1, votes = 0;
                for (int x = 0; x < width; x += 2)
                {
                    int i = top + x * 4;
                    int green = pixels[i];
                    int warmth = pixels[i + 1] - pixels[i - 1];
                    if (green < 60 || warmth is < -3 or > 94 || green - pixels[bottom + x * 4] < Math.Max(13, green / 5))
                        continue;
                    if (x - last > 10 || left < 0)
                    {
                        if (votes >= 82 && votes * 3 > last - left)
                            candidates.Add(new(left, last + 2, y, votes));
                        left = x;
                        votes = 0;
                    }
                    votes++;
                    last = x;
                }
                if (votes >= 82 && votes * 3 > last - left)
                    candidates.Add(new(left, last + 2, y, votes));
            }
        }

        List<Edge> selected = [];
        foreach (var e in candidates.OrderByDescending(c => c.Votes * 4 - c.Width))
        {
            if (e.Width < 255 || e.Y < e.Width * .055 ||
                selected.Any(other => Math.Abs(e.Y - other.Y) < .045 * Math.Max(e.Width, other.Width)
                    && other.Left < e.Right && other.Right > e.Left)) continue;
            selected.Add(e);
            if (selected.Count == 36) break;
        }
        return selected.OrderBy(e => e.Y);
    }

    internal static byte[] Pixels(Bitmap image)
    {
        int length = checked(image.Width * image.Height * 4);
        byte[] pixels = GC.AllocateUninitializedArray<byte>(length);
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride == image.Width * 4)
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            else
                for (int y = 0; y < image.Height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * image.Width * 4, image.Width * 4);
        }
        finally { image.UnlockBits(data); }
        return pixels;
    }

    internal static List<Strip> Find(Bitmap image, byte[] pixels)
    {
        var rows = new List<Strip>();
        int width = image.Width;
        int Green(int x, int y) => pixels[(y * width + x) * 4 + 1];
        foreach (var edge in Edges(pixels, image.Width, image.Height))
        {
            double scale = edge.Width / 656.0;
            int Scale(int n) => (int)Math.Round(n * scale);
            var left = edge.Left + Scale(5);
            var right = Math.Min(image.Width, edge.Right - Scale(4));
            var top = Math.Max(0, edge.Y - Scale(46));
            var end = edge.Y - Scale(6);
            int h = end - top;
            if (h < 12 || right - left < 145) continue;
            var samples = new List<int>();
            for (int y = top; y < end; y += 3)
                for (int x = left; x < right; x += 4) samples.Add(Green(x, y));
            samples.Sort();
            int paper = samples[samples.Count * 6 / 10];
            if (paper < 64 || samples[samples.Count / 4] < paper * .68) continue;

            // The right border of a rune tile is taller than any text stroke.
            // Work back from the right-aligned name and split at a long blank gap.
            int first = -1, last = -1, ink = 0;
            for (int x = right - 1; x >= left; x--)
            {
                int strokes = 0;
                for (int y = top; y < end; y++)
                    if (Green(x, y) < paper * .56) strokes++;
                if (right - x > Scale(58) && strokes > h * .70) break;
                if (strokes > 0)
                {
                    if (first >= 0 && first - x > Scale(26)) break;
                    if (last == -1) last = x;
                    first = x;
                    ink += strokes;
                }
            }
            if (first < 0 || last - first < Scale(75) || right - last > Scale(38) ||
                ink < 90 * scale * scale || ink > .44 * h * (last - first + 1)) continue;
            var text = Rectangle.FromLTRB(Math.Max(left, first - Scale(2)), top, Math.Min(right, last + Scale(3)), end);
            var band = Rectangle.FromLTRB(edge.Left, top, Math.Min(edge.Right, image.Width), end);
            rows.Add(new Strip(band, text, paper));
        }
        return rows;
    }

    // Measure both the gold bottom rule and the crown above the tile. The
    // artwork inside a tile can be gold or purple in an ordinary slot too.
    internal static int[] GoldSlots(Strip row, byte[] pixels, Size size)
    {
        double scale = row.Band.Width / 656.0;
        int Scale(int n) => (int)Math.Round(n * scale);
        bool Stripe(int x, int y, bool crown)
        {
            int half = Scale(20);
            if (y < 0 || y >= size.Height || x - half < 0 || x + half >= size.Width) return false;
            int hits = 0, dark = 0;
            for (int u = x - half; u <= x + half; u++)
            {
                int p = (y * size.Width + u) * 4;
                int b = pixels[p], g = pixels[p + 1], r = pixels[p + 2];
                if (g < .78 * row.Paper) dark++;
                if (crown ? r > 1.10 * row.Paper && g > .90 * row.Paper && r - b > 32
                          : r > .82 * row.Paper && r - b > .42 * r && g - b > .20 * r && g >= .70 * r)
                    hits++;
            }
            // A highlighted row has an unbroken rim. A crown has dark gaps
            // between its three points, even when the row is highlighted.
            int width = 2 * half + 1;
            return crown ? hits >= .15 * width && dark >= .23 * width : hits >= .58 * width;
        }

        bool IsGold(int x, int baseline)
        {
            for (int y = baseline - Scale(5); y <= baseline + Scale(5); y++)
            {
                if (!Stripe(x, y, false)) continue;
                for (int top = y - Scale(55); top <= y - Scale(49); top++)
                    if (Stripe(x, top, true)) return true;
            }
            return false;
        }

        List<int> At(int baseline)
        {
            var slots = new List<int>();
            for (int i = 0; i < 10; i++)
            {
                int x = row.Band.Left + Scale(30 + 54 * i);
                if (IsGold(x, baseline)) slots.Add(i + 1);
            }
            return slots;
        }

        // Longer combinations put their runes on a line above the name.
        var marked = At(row.Band.Bottom + Scale(6));
        if (marked.Count == 0) marked = At(row.Band.Bottom - Scale(39));
        return marked.ToArray();
    }

    internal const int Pitch = 104;

    internal static Bitmap Sheet(Bitmap image, List<Strip> rows, bool highContrast)
    {
        var sheet = new Bitmap(1408, rows.Count * Pitch, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(sheet);
        graphics.Clear(Color.White);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        using var attributes = new ImageAttributes();
        for (int i = 0; i < rows.Count; i++)
        {
            var strip = rows[i];
            var src = strip.Text;
            int h = strip.OutputHeight;
            var target = new Rectangle(24, i * Pitch + (Pitch - h) / 2,
                Math.Min(1360, (int)Math.Round((double)h * src.Width / src.Height)), h);
            float gain = (highContrast ? 8f : 2.15f) * 255 / strip.Paper;
            float offset = highContrast ? -4.4f : -.58f;
            var matrix = new ColorMatrix
            {
                Matrix00 = 0, Matrix10 = gain, Matrix11 = gain, Matrix12 = gain,
                Matrix22 = 0, Matrix40 = offset, Matrix41 = offset, Matrix42 = offset
            };
            attributes.SetColorMatrix(matrix);
            graphics.DrawImage(image, target, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attributes);
        }
        return sheet;
    }
}
