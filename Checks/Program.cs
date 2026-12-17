using RuneshapeLens;
using System.Diagnostics;

if (args.Contains("--icon")) { Review.Icon(); return; }
if (args.Contains("--window"))
{
    using var client = Process.GetProcessesByName("PathOfExileSteam").Single();
    var window = Game.FromWindow(client.MainWindowHandle);
    Tests.Expect(window.HasValue, "Recognize the Steam game window");
    Console.WriteLine($"Game client {window?.Bounds}");
    return;
}

if (args.Contains("--view"))
{
    var review = new Thread(() => Review.Render(args.First(File.Exists), !args.Contains("--preview")));
    review.SetApartmentState(ApartmentState.STA);
    review.Start();
    review.Join();
    return;
}

await Tests.Domain();
Console.WriteLine($"{Tests.Count} price, carry, cache and rating checks passed");
if (args.Contains("--bundled")) Tests.Expect(BundledOcr.Available, "English model embedded");
var reader = new Reader(!args.Contains("--bundled"));
Console.WriteLine(reader.Engine);
using var http = Market.NewClient();
var market = new Market("Conquerors of Wraeclast", Files.Home, http);
market.Load();
if (args.Contains("--update")) await market.RefreshAsync(default);
Console.WriteLine($"{market.Quotes.Count} quotes {market.Healthy} feeds {string.Join(",", market.Errors)}");
var matcher = new Matcher(market.Quotes.Values.Select(q => q.Name));
using (var blank = new Bitmap(2560, 1440))
    Tests.Expect(await reader.ScanAsync(blank, matcher) is { IsIsland: false, Rows.Count: 0 }, "Blank game frame");
var files = args.Where(File.Exists).ToList();
if (args.Contains("--examples"))
    files.AddRange(new[] { "calibrate.png", "pricing.png", "world-region.png" }
        .Select(name => Path.Combine(Files.Original, "current", "docs", name)));
foreach (var path in files.Distinct())
{
    using var source = new Bitmap(path);
    if (args.Contains("--carry-panel") && source.Width == 1718 && source.Height == 767)
        Tests.FramePositions(source);
    if (args.Contains("--island") && source.Width == 1069 && source.Height == 845)
        await Tests.IslandVariants(reader, matcher, source);
    if (Path.GetFileName(path) == "pricing.png")
    {
        using var loneRow = new Bitmap(2560, 1440, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(loneRow))
        {
            graphics.Clear(Color.FromArgb(25, 30, 22));
            graphics.DrawImage(source, new Rectangle(71, 231, 993, 93), new Rectangle(0, 332, 745, 70), GraphicsUnit.Pixel);
        }
        var single = await reader.ScanAsync(loneRow, matcher);
        if (args.Contains("--details"))
            Console.WriteLine("Single row    " + string.Join(" / ", single.Rows.Select(r => r.Read.Raw + " => " + r.Read.Label)) + " / " + single.Message);
        Tests.Expect(single.Rows.Count == 1 && single.Rows[0].Read.Label == "6× Armourer's Scrap", "One-row 1440p panel");
        if (reader.Engine == "Windows OCR")
        {
            using var clipped = new Bitmap(800, 360);
            using (var g = Graphics.FromImage(clipped))
            {
                g.Clear(Color.FromArgb(185, 175, 158));
                g.DrawImage(source, new Rectangle(66, 94, 242, 40), new Rectangle(450, 342, 242, 40), GraphicsUnit.Pixel);
            }
            var retry = await reader.ScanAsync(clipped, matcher);
            Tests.Expect(retry.Rows.Count == 1 && retry.Rows[0].Read.Label == "6× Armourer's Scrap", "Borderless text fallback");
        }
    }
    foreach (var scale in args.Contains("--scales") ? new double[] { 1, .67, .75, 1.33, 2 } : [1])
    {
        using var image = scale == 1 ? new Bitmap(source) :
            new Bitmap(source, (int)(source.Width * scale), (int)(source.Height * scale));
        if (args.Contains("--details"))
        {
            var candidate = IslandPanel.Find(image.Size, RuneshapeLens.Panel.Pixels(image));
            if (candidate.Count > 0) Console.WriteLine($"Island panel candidate  {candidate[0].Band} × {candidate.Count}");
        }
        var sw = Stopwatch.StartNew();
        var scan = await reader.ScanAsync(image, matcher);
        sw.Stop();
        if (args.Contains("--island")) Tests.Island(scan, image.Size);
        if (scan.IsIsland)
        {
            Tests.Expect(Tests.Expected(path) == null && !args.Contains("--gem-panel") && !args.Contains("--carry-panel"),
                "Island on a non-island screen");
            Console.WriteLine($"{Path.GetFileName(path)} ×{scale}   {scan.Rumours.Length} rumours   {sw.ElapsedMilliseconds}ms   {scan.Message}");
            foreach (var r in scan.Rumours)
                Console.WriteLine($" {r.Bounds} | {r.Raw} => {r.Label} | {r.Grade} {r.Match?.Map} {r.Match?.Effect}");
            continue;
        }
        var labels = scan.Rows.Select(row => row.Read.Label);
        Console.WriteLine($"{Path.GetFileName(path)} ×{scale}   {scan.Rows.Count} rows   {sw.ElapsedMilliseconds}ms");
        var expected = args.Contains("--gem-panel") ? Tests.GemPanel :
            args.Contains("--carry-panel") ? Tests.CarryPanel : Tests.Expected(path);
        if (expected != null)
            Tests.Expect(labels.SequenceEqual(expected), string.Join(" | ", labels));
        if (args.Contains("--carry-panel"))
            Tests.CheckCarries(scan, market, image.Size, ["1 Toxic,3 Wisdom", "1 Prismatic,3 Adaptive",
                "1 Rage,3 Tidal", "1 Adaptive,3 Soul"]);
        else if (args.Contains("--gem-panel"))
            Tests.CheckCarries(scan, market, image.Size, ["2 Prismatic", "2 Celestial", "2 Celestial",
                "2 Prismatic", "2 Celestial", "2 Prismatic"]);
        else if (Path.GetFileName(path) == "short.png")
            Tests.CheckCarries(scan, market, image.Size, ["3 Wisdom", "3 Adaptive", "3 Soul"]);
        else if (Path.GetFileName(path) is "calibrate.png" or "pricing.png" or "Remnant_Selection.png")
            Tests.CheckCarries(scan, market, image.Size, Enumerable.Repeat("", expected!.Length).ToArray());
        if (args.Contains("--details"))
            foreach (var r in Matcher.Price(scan.Rows, market))
                Console.WriteLine($" {r.Bounds.Y} | {r.Read.Raw} => {r.Read.Label} | {r.Price} | {string.Join(", ", r.Read.Carries.Select(c => c.Label))}");
    }
}
Console.WriteLine($"{Tests.Count} checks passed");
