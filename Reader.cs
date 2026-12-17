using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace RuneshapeLens;

internal record Scan(List<(Rectangle Bounds, Reading Read)> Rows, string Message)
{
    internal Rumour[] Rumours { get; init; } = [];
    internal bool IsIsland => Rumours.Length > 0;
}

internal sealed class Reader
{
    private readonly OcrEngine? windows;
    private static readonly string Tesseract = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tesseract-OCR", "tesseract.exe");

    internal Reader(bool useWindows = true)
    {
        if (!useWindows) return;
        try { windows = OcrEngine.TryCreateFromLanguage(new Language("en-US")); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private static bool CanReadOffline => BundledOcr.Available || File.Exists(Tesseract);
    internal string Engine => windows != null ? "Windows OCR" : BundledOcr.Available ? "Built-in OCR" :
        File.Exists(Tesseract) ? "Tesseract OCR" : "No English OCR";

    private async Task<OcrResult> RecognizeImage(Bitmap sheet)
    {
        var rect = new Rectangle(Point.Empty, sheet.Size);
        var data = sheet.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] buffer = new byte[sheet.Width * sheet.Height * 4];
        try { Marshal.Copy(data.Scan0, buffer, 0, buffer.Length); }
        finally { sheet.UnlockBits(data); }
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(buffer.AsBuffer(), BitmapPixelFormat.Bgra8,
            sheet.Width, sheet.Height, BitmapAlphaMode.Ignore);
        return await windows!.RecognizeAsync(bitmap);
    }

    private async Task<string[]> Recognize(Bitmap sheet, int count)
    {
        var result = await RecognizeImage(sheet);
        var words = result.Lines.SelectMany(line => line.Words).ToArray();
        return Enumerable.Range(0, count).Select(i => string.Join(" ", words
            .Where(w => (int)((w.BoundingRect.Top + w.BoundingRect.Height / 2) / Panel.Pitch) == i)
            .OrderBy(w => w.BoundingRect.Left).Select(w => w.Text))).ToArray();
    }

    // A clipped row or another overlay can hide the bottom edge. Accept only
    // exact stack names on a light background in this wider search.
    private async Task<Scan?> ReadWithoutEdges(Bitmap frame, Matcher matcher)
    {
        if (windows == null) return null;
        int width = Math.Min(frame.Width, frame.Height);
        float factor = Math.Min(1, (float)OcrEngine.MaxImageDimension / frame.Height);
        using var left = new Bitmap(Math.Max(1, (int)(width * factor)), Math.Max(1, (int)(frame.Height * factor)));
        using (var g = Graphics.FromImage(left))
            g.DrawImage(frame, new Rectangle(Point.Empty, left.Size), new Rectangle(0, 0, width, frame.Height), GraphicsUnit.Pixel);
        var result = await RecognizeImage(left);
        var found = new List<(Rectangle Bounds, Reading Read)>();
        foreach (var line in result.Lines)
        {
            var read = matcher.Parse(line.Text);
            if (!read.Complete || read.Approximate || line.Words.Count == 0) continue;
            var last = line.Words[^1].BoundingRect;
            int x = Math.Clamp((int)last.Right, 0, left.Width - 1);
            int y = Math.Clamp((int)(last.Top + last.Height / 2), 0, left.Height - 1);
            if (left.GetPixel(x, y).G < 75) continue;
            int right = (int)(x / factor + last.Height / factor * .4);
            int h = Math.Max(16, (int)(last.Height / factor * 1.8));
            int w = Math.Min(right, h * 16);
            found.Add((new Rectangle(right - w, (int)(y / factor) - h / 2, w, h), read));
        }
        return found.Count == 0 ? null : new Scan(found.OrderBy(r => r.Bounds.Y).ToList(), "Windows OCR, text only");
    }

    private static async Task<string> ExternalTesseract(Bitmap sheet)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(Tesseract, "stdin stdout -l eng --psm 6 tsv")
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
        };
        process.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var registration = timeout.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
        });
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using (var stream = process.StandardInput.BaseStream)
            sheet.Save(stream, ImageFormat.Png);
        await process.WaitForExitAsync(timeout.Token);
        if (process.ExitCode != 0) throw new InvalidDataException((await stderr).Trim());
        return await stdout;
    }

    private static async Task<string[]> Alternate(Bitmap sheet, int count, bool rewards = false)
    {
        var tsv = BundledOcr.Available ? BundledOcr.Read(sheet) : await ExternalTesseract(sheet);
        string[] lines = new string[count];
        foreach (var line in tsv.Split('\n'))
        {
            var fields = line.Split('\t');
            if (fields.Length != 12 || fields[0] != "5") continue;
            int row = (int.Parse(fields[7]) + int.Parse(fields[9]) / 2) / Panel.Pitch;
            // Tesseract sometimes treats the vertical parchment border after
            // a reward name as a full-height word.
            if (rewards && row >= 0 && row < count && lines[row] != null && int.Parse(fields[9]) >= 76
                && double.TryParse(fields[10], System.Globalization.CultureInfo.InvariantCulture, out var confidence)
                && confidence < 70) continue;
            if (row >= 0 && row < count) lines[row] += " " + fields[11].Trim();
        }
        return lines.Select(v => v?.Trim() ?? "").ToArray();
    }

    private async Task<Scan?> ReadIsland(Bitmap image, List<Panel.Strip> strips)
    {
        var readings = strips.Select(_ => new List<string>()).ToArray();
        Rumour[] results = [];
        bool alternate = false;
        foreach (var pass in new[] { 0, 1, 2 })
        {
            bool offline = windows == null || pass == 2;
            if (offline && !CanReadOffline) continue;
            using var sheet = IslandPanel.Sheet(image, strips, pass == 1, offline && pass == 2 && windows == null);
            int count = sheet.Height / Panel.Pitch;
            int variants = count / strips.Count;
            try
            {
                var raw = offline ? await Alternate(sheet, count) : await Recognize(sheet, count);
                alternate |= offline;
                for (int n = 0; n < count; n++) readings[n / variants].Add(raw[n]);
                results = strips.Select((row, i) => Expeditions.Identify(row.Band, readings[i])).ToArray();
                if (results.All(r => r.Match != null && !r.Uncertain)) break;
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        if (results.Length == 0) return null;
        if (results.All(r => r.Match == null))
        {
            // If all the handwriting failed, confirm the printed heading
            // before offering the manual lookup for an unreadable panel.
            using var banner = IslandPanel.Header(image, strips[0].Band);
            try
            {
                var heading = windows == null ? await Alternate(banner, 1) : await Recognize(banner, 1);
                string key = Matcher.Key(heading[0]);
                if (Matcher.Distance(key, "islandrumours") > 3) return null;
            }
            catch (Exception ex) { Debug.WriteLine(ex); return null; }
        }
        return new Scan([], alternate && windows != null ? "Windows OCR + Tesseract" : Engine) { Rumours = results };
    }

    internal async Task<Scan> ScanAsync(Bitmap image, Matcher matcher)
    {
        var pixels = Panel.Pixels(image);
        var island = IslandPanel.Find(image.Size, pixels);
        if (island.Count > 0 && await ReadIsland(image, island) is { } scan) return scan;
        var rows = Panel.Find(image, pixels);
        if (rows.Count == 0) return await ReadWithoutEdges(image, matcher)
            ?? new Scan([], "Open Runeshape Combinations or hover over an island to show its rumours.");
        return await ReadRewards(image, pixels, matcher, rows);
    }

    private async Task<Scan> ReadRewards(Bitmap image, byte[] pixels, Matcher matcher, List<Panel.Strip> rows)
    {
        var readings = rows.Select(_ => new Reading("", null, null)).ToArray();
        string? failure = null;
        bool useWindows = windows != null;
        bool usedFallback = false;
        foreach (var pass in new[] { 0, 1, 2 })
        {
            bool fallback = !useWindows || pass == 2;
            if (fallback && !CanReadOffline) continue;
            int[] todo = Enumerable.Range(0, rows.Count)
                .Where(i => !readings[i].Complete || readings[i].Approximate).ToArray();
            if (todo.Length == 0) break;
            var pending = todo.Select(i => rows[i]).ToList();
            if (pass == 2 && usedFallback) pending = pending.Select(row => row with { OutputHeight = 58 }).ToList();
            using var sheet = Panel.Sheet(image, pending, pass == 1 || (pass == 2 && !usedFallback));
            try
            {
                var results = fallback ? await Alternate(sheet, todo.Length, true) : await Recognize(sheet, todo.Length);
                usedFallback |= fallback;
                for (int j = 0; j < results.Length; j++)
                {
                    var r = matcher.Parse(results[j]);
                    int i = todo[j];
                    if (r.Complete || (readings[i].Name == null && (r.Name != null || readings[i].Raw.Length == 0)))
                        readings[i] = r;
                }
            }
            catch (Exception ex)
            {
                failure = ex.Message;
                if (!fallback) useWindows = false;
            }
        }

        var found = new List<(Rectangle Bounds, Reading Read)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var read = readings[i];
            if (read.Name == null && read.Count == null) continue;
            var slots = Panel.GoldSlots(rows[i], pixels, image.Size);
            if (slots.Length > 0) read = read with { Carries = Carry.Resolve(read, slots) };
            found.Add((rows[i].Band, read));
        }
        if (found.Count == 0)
        {
            if (useWindows && await ReadWithoutEdges(image, matcher) is { } retry) return retry;
            string reason = failure ?? (useWindows || usedFallback
                ? "Found the rows but couldn't match their names. Try a screenshot in Lens."
                : "Install English OCR in Windows language settings.");
            return new([], reason);
        }
        return new(found, usedFallback && useWindows ? "Windows OCR + Tesseract" : usedFallback ? "Tesseract OCR" : Engine);
    }
}
