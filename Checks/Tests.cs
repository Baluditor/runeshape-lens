using RuneshapeLens;
using System.Net;
using System.Net.Http.Headers;

internal static class Tests
{
    internal static readonly string[] GemPanel = ["Support: Healing Runes", "Skill: Skyfall",
        "Skill: Triskelion Cascade", "Skill: Runic Reprieve", "Skill: Leylines", "Skill: Animus Exchange"];
    internal static readonly string[] CarryPanel = ["Unique Jewellery", "1× Greater Jeweller's Orb",
        "1× Cyclonic Alloy", "3× Exalted Orb"];
    internal static int Count { get; private set; }

    internal static void Expect(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Count++;
    }

    private const string Json = """
    {
      "core": { "primary": "divine", "rates": { "exalted": 200, "chaos": 25 } },
      "items":[{"id":"scrap","name":"Armourer's Scrap"},{"id":"divine","name":"Divine Orb"},
               {"id":"exalted","name":"Exalted Orb"},{"id":"chaos","name":"Chaos Orb"},{"id":"no","name":"Missing"}],
      "lines":[{"id":"divine","primaryValue":1},{"id":"exalted","primaryValue":0.004},
               {"id":"scrap","primaryValue":0.01},{"id":"no","primaryValue":null},{"id":"chaos","primaryValue":0.04}]
    }
    """;

    private sealed class FeedHandler : HttpMessageHandler
    {
        internal readonly List<HttpRequestMessage> Calls = [];
        internal HttpStatusCode Code = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls.Add(request);
            var result = new HttpResponseMessage(Code) { Content = new StringContent(Json) };
            result.Headers.ETag = new EntityTagHeaderValue("\"test\"");
            return Task.FromResult(result);
        }
    }

    internal static async Task Domain()
    {
        Ratings();
        var matcher = new Matcher(["Uncut Skill Gem (Level 7)", "Uncut Spirit Gem (Level 7)", "Gemcutter's Prism"]);
        Expect(matcher.Parse("6x Armourer’s Scrap") is { Count: 6, Name: "Armourer's Scrap" }, "Apostrophe");
        Expect(matcher.Parse("Ix Greater Glacial Rune") is { Count: 1, Name: "Greater Glacial Rune" }, "Stack OCR");
        Expect(matcher.Parse("1x Gemcutter's Prism").Complete, "Gemcutter is currency");
        Expect(matcher.Parse("10× Divine Orb").Count == 10, "Two digits");
        Expect(matcher.Parse("Exalted Orb").Count == null, "Unknown quantity");
        Expect(matcher.Parse("Unique Jewellery") is { Complete: true, Approximate: false, UniqueCategory: true },
            "Unique Jewellery has no printed quantity");
        Expect(matcher.Parse("Unique").Name == null && matcher.Parse("Unique unknown").Name == null,
            "A category needs an exact label");
        Expect(Matcher.Recipe(matcher.Parse("Unique Ring")).SequenceEqual(["Celestial", "Sky", "Cold", "Wisdom"]) &&
            Matcher.Recipe(matcher.Parse("Unique Staff")).SequenceEqual(Matcher.Recipe(matcher.Parse("Unique Wand"))),
            "Different unique categories can share a recipe");
        Expect(Carry.Resolve(matcher.Parse("1x Exalted Orb"), [2])[0].Name == "Protective" &&
            Carry.Resolve(matcher.Parse("2x Exalted Orb"), [2])[0].Name == "Arcane" &&
            Carry.Resolve(matcher.Parse("3x Exalted Orb"), [2])[0].Name == "Moon", "Match each stack size separately");
        foreach (var uncertain in new[] { "Exalted Orb", "4x Exalted Orb", "1x Ancient Rune of Splintcrs", "1x Mystery Orb" })
            Expect(Carry.Resolve(matcher.Parse(uncertain), [1])[0].Name == "Check rune", "No guess for " + uncertain);
        Expect(Carry.Resolve(matcher.Parse("1x Exalted Orb"), [1, 3]).All(c => c.Name == "Check rune"),
            "Reject a recipe shorter than the marked slots");
        Expect(Carry.Resolve(matcher.Parse("1x Krillson's Bay Key"), [1, 2, 10]).Select(c => c.Slot)
            .SequenceEqual([1, 2, 10]), "Keep repeated runes in slot order");
        using (var stream = typeof(Reading).Assembly.GetManifestResourceStream("recipes.json")!)
        using (var doc = System.Text.Json.JsonDocument.Parse(stream))
        {
            var ids = doc.RootElement.EnumerateArray().SelectMany(r => r.EnumerateArray().Skip(2))
                .Select(r => r.GetString()!).Distinct().ToArray();
            Expect(ids.Length == 33 && ids.All(id => Carry.Describe(1, id).Effect != ""), "Every rune has an effect");
        }
        Expect(matcher.Parse("1x Uncut Spirit Gem (Level 7)").Name == "Uncut Spirit Gem (Level 7)", "Exact gem");
        foreach (var bad in new[] { "Uncut Skill Gem", "Uncut Skill Gem (Level 8)", "Uncut Skil Gem (Level 7)",
                     "Uncut Skill Gem (Level I9)", "Thaumaturgic Flux", "Greter Glacial Rune", "Unrelated item" })
            Expect(matcher.Parse("1x " + bad).Name == null, "Reject " + bad);
        Expect(matcher.Parse("1x Ancient Rune of Splintcrs").Approximate, "Mark a near match");
        Expect(Matcher.Search("  6x armou") == ("armou", 6), "Stack search");
        foreach (var label in GemPanel)
        {
            var read = matcher.Parse(label);
            Expect(read is { Count: 1, Complete: true, Approximate: false } && read.Label == label, label);
        }
        Expect(matcher.Parse("SkiII. Skyfall").Name == "Skyfall", "OCR punctuation and case");
        Expect(matcher.Parse("support:Healing Runes").Name == "Healing Runes", "Attached label");
        Expect(matcher.Parse("Skill: Skyfall (Level 20)").Name == "Skyfall (Level 20)", "Explicit gem level");
        Expect(matcher.Parse("2x Skill: Leylines").Count == 2, "Explicit quantity wins");
        Expect(matcher.Parse("Skill: Skyfali").Approximate, "Mark a near match");
        foreach (var label in new[] { "Skill: Exalted Orb", "Support: Skyfall", "Skill: Healing Runes",
                     "Skill: Skyfall (Level 19)", "Skill: Skyfall Level ?" })
            Expect(matcher.Parse(label).Name == null, "Reject " + label);
        var skyfall = matcher.Parse(GemPanel[1]);
        var url = GemAsk.TradeUrl("Test League", skyfall);
        Expect(url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Test%20League?q=") &&
            Uri.UnescapeDataString(url).EndsWith("""{"query":{"status":{"option":"any"},"type":"Skyfall"},"sort":{"price":"asc"}}"""),
            "Browser search uses the selected league and gem type");
        Expect(GemAsk.Parse("2,5 div") is { Amount: 2.5m, Unit: "div" } &&
            GemAsk.Parse("0 ex") == null && GemAsk.Parse("1 unknown") == null, "Listing units");

        var values = Market.Parse(Json);
        Expect(values["Divine Orb"] == 200 && values["Exalted Orb"] == 1 && values["Chaos Orb"] == 8,
            "Reference rates");
        Expect(values["Armourer's Scrap"] == 2 && !values.ContainsKey("Missing"), "Price conversion and null");
        Expect(Market.Parse(Json.Replace("\"primary\": \"divine\"", "\"primary\": \"exalted\""))
            ["Armourer's Scrap"] == .01m, "Exalted primary");
        try { Market.Parse(Json.Replace("\"exalted\": 200", "\"exalted\": 0")); Expect(false, "Missing rate"); }
        catch (InvalidDataException) { Count++; }

        var temp = Directory.CreateTempSubdirectory("Runeshape-Tests-");
        try
        {
            var handler = new FeedHandler();
            using var http = new HttpClient(handler);
            Market Load(string league = "Test League")
            {
                var m = new Market(league, temp.FullName, http);
                m.Load();
                return m;
            }
            var market = Load();
            await market.RefreshAsync(default);
            Expect(handler.Calls.Count == 5 && market.Healthy == 5, "Refresh all categories");
            Expect(handler.Calls[0].RequestUri!.Query.Contains("Test%20League"), "League encoding");
            Expect(Load("Hardcore").Quotes.Count == 1, "League isolation");
            var warm = Load();
            await warm.RefreshAsync(default);
            Expect(handler.Calls.Count == 5 && warm.Quotes["divineorb"].Each == 200, "Warm restart");
            var rows = Matcher.Price([(new Rectangle(62, 200, 654, 40), matcher.Parse("4x Armourer's Scrap")),
                    (new Rectangle(62, 265, 654, 40), matcher.Parse("6x Armourer's Scrap"))], warm);
            Expect(rows[0].Total == 8 && rows[1].Total == 12, "Different quantities stay separate");
            var tags = Overlay.LayoutRows(new Size(2560, 1440), rows);
            Expect(!tags[0].Best && tags[1].Best && tags[0].Box.Bottom < tags[1].Box.Top &&
                tags[0].Box.Left > rows[0].Bounds.Right, "Overlay positioning and ranking");
            void Age(int hours)
            {
                foreach (var path in temp.EnumerateFiles("*.json", SearchOption.AllDirectories))
                {
                    var feed = Files.Read<Market.Feed>(path.FullName)!;
                    Files.Write(path.FullName, feed with { Checked = DateTimeOffset.UtcNow.AddHours(-hours),
                        Next = DateTimeOffset.UtcNow.AddMinutes(-1) });
                }
            }
            Age(2);
            handler.Code = HttpStatusCode.BadGateway;
            var outage = Load();
            await outage.RefreshAsync(default);
            Expect(outage.Errors.Count == 5 && outage.Quotes["chaosorb"].Each == 8 &&
                !Market.Fresh(outage.Quotes["chaosorb"].Checked), "Failed refresh retains marked quotes");
            await outage.RefreshAsync(default);
            Expect(handler.Calls.Count == 10, "Backoff after failure");
            handler.Code = HttpStatusCode.NotModified;
            var validated = Load();
            await validated.RefreshAsync(default);
            Expect(validated.Healthy == 5 && handler.Calls.Last().Headers.IfNoneMatch.Count == 1, "ETag revalidation");
            Age(25);
            var expired = Load();
            Expect(expired.Quotes.Count == 1, "Expired quotes");
            handler.Code = HttpStatusCode.TooManyRequests;
            await expired.RefreshAsync(default);
            await expired.RefreshAsync(default);
            Expect(handler.Calls.Count == 16, "Rate limit stops all requests");
            File.WriteAllText(temp.GetFiles("Currency.json", SearchOption.AllDirectories).Single().FullName, "{");
            Expect(Load().Quotes.Count == 1, "Corrupt cache");
            var asks = Load();
            var ask = GemAsk.Parse("1 ex")!;
            asks.SaveAsk(skyfall, ask);
            var reward = Load().Price(Rectangle.Empty, skyfall);
            Expect(reward is { Ask: not null, Price: "1 ex", Total: null }, "Saved ask survives a restart");
            Expect(!Overlay.LayoutRows(new Size(2560, 1440), [reward])[0].Best, "Never rank an ask");
            Expect(Load("Hardcore").Price(Rectangle.Empty, skyfall).Ask == null, "No cross-league asks");
            Expect(asks.Price(Rectangle.Empty, matcher.Parse("Skill: Skyfall (Level 20)")).Ask == null,
                "No cross-level asks");
            Expect(asks.Price(Rectangle.Empty, matcher.Parse("Skill: Skyfali")).Ask == null,
                "No ask on uncertain OCR");
            asks.SaveAsk(skyfall, ask with { Seen = DateTimeOffset.UtcNow.AddHours(-25) });
            Expect(Load().Price(Rectangle.Empty, skyfall).Ask == null, "Ignore expired listings");
            asks.SaveAsk(skyfall, null);
            Expect(Load().Price(Rectangle.Empty, skyfall).Ask == null, "Remove saved listing");
        }
        finally { temp.Delete(true); }
    }

    internal static void Island(Scan scan, Size size)
    {
        var rumours = scan.Rumours;
        Expect(scan.Rows.Count == 0 && rumours.Length == 3, "Three rumours, no logbook or price");
        Expect(rumours.Select(r => r.Match?.Name).SequenceEqual(["Wild roaming free", "Unknown ruins", "Sulphite!"]),
            "Recognize all three handwritten rumours");
        Expect(rumours.Select(r => r.Match?.Grade).SequenceEqual(["D", "B", "A"]), "Read grades in display order");
        Expect(rumours.All(r => !r.Uncertain), "Confident readings on the test panel " +
            string.Join(", ", rumours.Where(r => r.Uncertain).Select(r => r.Raw)));
        var tags = Overlay.LayoutIsland(size, rumours);
        Expect(tags.All(t => new Rectangle(Point.Empty, size).Contains(t.Box)), "Labels stay inside the client");
        Expect(tags[0].Box.Bottom < tags[1].Box.Top && tags[1].Box.Bottom < tags[2].Box.Top, "Separate grade labels");
        Expect(tags.Single(t => t.Best).Row.Match?.Map == "Scorched Cay", "Highest rating for Sulphite");
    }

    internal static async Task IslandVariants(Reader reader, Matcher matcher, Bitmap source)
    {
        // Use the example's paper and lettering to test different positions,
        // row counts and a covered line in a full-size client.
        foreach (int x in new[] { 0, 1000, 2010 })
        {
            using var frame = new Bitmap(2560, 1440, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.FromArgb(12, 31, 33));
                g.DrawImageUnscaled(source, x - 180, x / 4);
            }
            var scan = await reader.ScanAsync(frame, matcher);
            Island(scan, frame.Size);
            var labels = Overlay.LayoutIsland(frame.Size, scan.Rumours);
            Expect(labels.All(t => t.Box.Left >= x + 530 || t.Box.Right <= x), "Don't cover the island");
            Expect(labels.All(t => Math.Abs(t.Box.Top + t.Box.Height / 2 - t.Row.Bounds.Top - t.Row.Bounds.Height / 2) <= 2),
                "Each rating lines up with its own rumour");
        }

        foreach (int lines in new[] { 1, 2, 3 })
        {
            using var frame = new Bitmap(source.Width, source.Height);
            using (var g = Graphics.FromImage(frame))
            {
                g.DrawImageUnscaled(source, 0, 0);
                if (lines == 3)
                {
                    using var paper = new SolidBrush(Color.FromArgb(164, 155, 141));
                    g.FillRectangle(paper, 329, 328, 230, 52);
                }
                else g.DrawImage(source, new Rectangle(0, 274 + 54 * lines, source.Width, 170),
                    new Rectangle(0, 436, source.Width, 170), GraphicsUnit.Pixel);
            }
            var scan = await reader.ScanAsync(frame, matcher);
            Expect(scan.Rumours.Length == lines && scan.Rumours[0].Grade == "D", "Stop before logbook on " + lines + " rows");
            if (lines == 3) Expect(scan.Rumours[1].Grade == "?" && scan.Rumours[2].Grade == "A", "A blank preserves alignment");
        }
        using var covered = new Bitmap(source);
        using (var g = Graphics.FromImage(covered))
        {
            using var paper = new SolidBrush(Color.FromArgb(164, 155, 141));
            g.FillRectangle(paper, 294, 278, 300, 149);
        }
        var unknown = await reader.ScanAsync(covered, matcher);
        Expect(unknown.Rumours.Length == 3 && unknown.Rumours.All(r => r.Match == null),
            "The printed header can identify a panel with no legible names");
    }

    private static void Ratings()
    {
        string[] grades = ["S+", "A+", "A", "A", "A", "B", "B", "B", "B", "D", "D",
            "A", "A", "C", "C", "A", "A", "B", "B", "S+", "A", "B+", "B+", "B+"];
        Expect(Expeditions.All.Select(a => a.Grade).SequenceEqual(grades), "All 24 grades in sheet order");
        var box = new Rectangle(2014, 201, 522, 54);
        foreach (var item in Expeditions.All)
        {
            var read = Expeditions.Identify(box, [item.Name.ToUpperInvariant() + "..."]);
            Expect(read.Match == item && !read.Uncertain, item.Name);
        }
        Rumour Lookup(params string[] raw) => Expeditions.Identify(box, raw);
        Expect(Lookup("Wild,.Roaming Free").Grade == "D" && Lookup("Wild roamiwq free...").Grade == "D", "Odd punctuation");
        Expect(Lookup("Uwkwoww ruiws...").Grade == "B" && Lookup("5ulphite!").Grade == "A", "Handwriting");
        Expect(Lookup("Uhtred").Grade == "B+" && Lookup("Medhed").Grade == "B+" && Lookup("Aldurs").Grade == "S+", "Saga aliases");
        Expect(Lookup("Uhtred's Logbook").Match == null && Lookup("Consumes:").Match == null, "Footer is never a rumour");
        Expect(Lookup("Unknown ruins", "Something Fishy").Match == null && Lookup("Unknown").Match == null &&
            Lookup("Fight at the river").Match == null && Lookup("").Grade == "?", "Abstain on missing or conflicting text");
        Expect(Expeditions.Search("Stardrinker").Single().Grade == "A" && Expeditions.Search("Uhtred's Saga").Single().Grade == "B+",
            "Different grades for boss and saga");
        Expect(Expeditions.Search("Runestones").Single().Grade == "S+" && Expeditions.Search("Barren Atoll").Single().Grade == "B",
            "Find by mod or map");
        Expect(Expeditions.Search("A").Length == 8 && Expeditions.Search("A+").Length == 1, "Grade filter");
        var matcher = new Matcher([]);
        Expect(Expeditions.Saga(matcher.Parse("1x Aldur's Saga")) is { Grade: "S+" } &&
            Expeditions.Saga(matcher.Parse("1x Uhtred's Saga"))?.Grade == "B+", "Rate saga rewards by exact name");
        var tags = Overlay.LayoutIsland(new Size(2560, 1440), [Lookup("It's warm"), Lookup("Almost paradise")]);
        Expect(tags.All(t => t.Box.Right < box.Left), "Labels go on the left near the right edge");
        var narrow = Overlay.LayoutIsland(new Size(620, 960),
            [Lookup("Cold as ice") with { Bounds = new Rectangle(50, 430, 522, 54) }]);
        Expect(narrow.Single().Box.Top >= 484 && narrow[0].Box.Right <= 620, "Stack below a centered panel");
    }

    internal static void FramePositions(Bitmap sample)
    {
        var source = RuneshapeLens.Panel.Pixels(sample);
        var row = RuneshapeLens.Panel.Find(sample, source).Single(r => r.Text.Left == 516 && r.Band.Top == 206);
        var test = new byte[source.Length];
        int[] marked = [2, 5, 7, 10];
        foreach (int slot in marked)
        {
            for (int y = 196; y <= 255; y++)
            {
                int start = (y * sample.Width + 65) * 4;
                Array.Copy(source, start, test, start + (slot - 1) * 54 * 4, 53 * 4);
            }
        }
        int[] Read(int offset)
        {
            var band = row.Band;
            band.Offset(0, offset);
            return RuneshapeLens.Panel.GoldSlots(row with { Band = band }, test, sample.Size);
        }
        Expect(Read(0).SequenceEqual(marked), "Several nonconsecutive slots, including the last slot");
        Expect(Read(45).SequenceEqual(marked), "Runes above the reward name");
        Expect(Read(63).Length == 0, "Never borrow a frame from the previous row");
        Array.Clear(test, 195 * sample.Width * 4, 12 * sample.Width * 4);
        Expect(Read(0).Length == 0, "A bottom border without a crown cannot identify a carry");
    }

    internal static void CheckCarries(Scan scan, Market market, Size client, string[] expected)
    {
        var prices = Matcher.Price(scan.Rows, market);
        var actual = prices.Select(p => string.Join(",", p.Read.Carries.Select(r => $"{r.Slot} {r.Name}"))).ToArray();
        Expect(actual.SequenceEqual(expected), "Gold slots " + string.Join(" / ", actual));
        var plain = prices.Select(p => market.Price(p.Bounds, p.Read with { Carries = [] })).ToArray();
        var tags = Overlay.LayoutRows(client, prices);
        var compact = Overlay.LayoutRows(client, plain);
        Expect(tags.Select(t => (t.Best, t.Reward.Price)).SequenceEqual(compact.Select(t => (t.Best, t.Reward.Price))),
            "Carry effects leave prices and ranking unchanged");
        Expect(tags.All(t => t.Box.Left >= 0 && t.Box.Right <= client.Width && t.Box.Bottom <= client.Height)
            && tags.Zip(tags.Skip(1)).All(pair => pair.First.Box.Bottom <= pair.Second.Box.Top), "Readable label positions");
        if (expected.All(s => s == ""))
            Expect(tags.Select(t => t.Box).SequenceEqual(compact.Select(t => t.Box)), "No expansion without gold slots");
        foreach (var p in prices.Where(p => p.Read.Name == "Unique Jewellery"))
            Expect(p.Total == null && p.Quote == null && p.Price == "No quote", "No price for a random unique");
        foreach (var p in prices.Where(p => p.Read.Name == "Exalted Orb"))
            Expect(p.Total == p.Read.Count, "Keep Exalted Orb totals");
    }

    internal static string[]? Expected(string path) => Path.GetFileName(path) switch
    {
        "calibrate.png" or "pricing.png" => [
            "1× Ancient Rune of Splinters", "1× Rune of the Blossom", "1× Rune of Culmination", "1× Rune of Vitality",
            "6× Armourer's Scrap", "1× Greater Adept Rune", "1× Greater Glacial Rune", "4× Armourer's Scrap",
            "1× Adept Rune", "1× Glacial Rune"],
        "short.png" => ["Unique Jewellery", "1× Greater Jeweller's Orb", "3× Exalted Orb"],
        "Remnant_Selection.png" => ["1× Cadigan's Epiphany", "1× Astrid's Creativity", "1× Aldur's Saga"],
        "world-region.png" or "Placement_Explosive.png" or "Final_Explosion_Placed.png" => [],
        _ => null
    };
}
