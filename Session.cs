using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using static RuneshapeLens.Palette;

namespace RuneshapeLens;

internal record Settings(string League, Keys Key)
{
    internal static readonly Keys[] Options = [Keys.F10, Keys.F2, Keys.F3, Keys.F6, Keys.F11];
    private static readonly string PathName = Path.Combine(Files.Home, "settings.json");
    internal static Settings Load()
    {
        if (Files.Read<Settings>(PathName) is { League.Length: > 0 } saved && Options.Contains(saved.Key)) return saved;
        var prior = Files.Read<Dictionary<string, JsonElement>>(Path.Combine(Files.Original, "config.json"));
        var league = prior?.GetValueOrDefault("LeagueName").ToString();
        return new(string.IsNullOrWhiteSpace(league) ? "Conquerors of Wraeclast" : league, Keys.F10);
    }

    internal void Save() => Files.Write(PathName, this);
}

internal sealed partial class Dashboard
{
    private readonly Reader reader = new();
    private readonly Overlay overlay = new();
    private readonly HttpClient http = Market.NewClient();
    private readonly System.Windows.Forms.Timer focusTimer = new() { Interval = 80 };
    private readonly System.Windows.Forms.Timer marketTimer = new() { Interval = 60_000 };
    private readonly CancellationTokenSource stop = new();
    private Settings settings = Settings.Load();
    private readonly record struct Session(Game Game, long Until);
    private record League(string Id);
    private Market market = null!;
    private bool enabled = true, registered, singleRegistered, scanning;
    private Game? foreground;
    private Session? session;
    private Scan? last;
    private string sourceLabel = "";
    private bool showIslands, showAll;
    private string? priceHint;
    private long revision;
    private Market? refreshing;

    private void Start(bool offline)
    {
        foreach (var key in Settings.Options)
            shortcuts.Items.Add(key.ToString(), null, (_, _) =>
            {
                Disarm();
                settings = settings with { Key = key };
                Save();
                State();
            });
        if (offline)
        {
            market = new Market(settings.League, Files.Home, http);
            market.Load();
            State();
            RenderResults();
            priceStatus.Text = $"poe.ninja    /    {market.Quotes.Count} prices    /    Offline preview";
            return;
        }
        ChooseLeague(settings.League);
        _ = LoadLeagues();
        focusTimer.Tick += (_, _) => Tick();
        marketTimer.Tick += (_, _) => _ = RefreshMarket(market);
        marketTimer.Start();
        focusTimer.Start();
        State();
    }

    private void Save()
    {
        try { settings.Save(); }
        catch (Exception ex) { footer.Text = "Couldn't save settings. " + ex.Message; }
    }

    private async Task LoadLeagues()
    {
        string[] names = ["Conquerors of Wraeclast", "HC Conquerors of Wraeclast", "Standard", "Hardcore"];
        Fill();
        var cache = Path.Combine(Files.Home, "leagues.json");
        var saved = Files.Read<League[]>(cache);
        if (saved?.Length > 0) { names = saved.Select(l => l.Id).ToArray(); Fill(); }
        if (saved != null && File.GetLastWriteTimeUtc(cache) > DateTime.UtcNow.AddHours(-6)) return;
        try
        {
            var active = await http.GetFromJsonAsync<League[]>(Market.Api + "leagues", stop.Token);
            if (active == null || active.Length == 0 || stop.IsCancellationRequested) return;
            names = active.Select(l => l.Id).ToArray();
            Fill();
            Files.Write(cache, active);
        }
        catch (Exception) { /* Keep the last league list offline. */ }

        void Fill()
        {
            leagues.Items.Clear();
            foreach (var name in names.Append(settings.League).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct())
                leagues.Items.Add(name, null, (_, _) => ChooseLeague(name));
        }
    }

    private void ChooseLeague(string league)
    {
        if (market?.League == league) return;
        Dismiss();
        settings = settings with { League = league };
        leagueButton.Text = league + "   ▾";
        market = new Market(league, Files.Home, http);
        market.Load();
        Save();
        RenderResults();
        _ = RefreshMarket(market);
    }

    private async Task RefreshMarket(Market target)
    {
        if (refreshing == target) return;
        refreshing = target;
        UpdateMarket();
        try { await target.RefreshAsync(stop.Token, UpdateMarket); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            if (refreshing == target) refreshing = null;
            UpdateMarket();
        }
        void UpdateMarket()
        {
            if (stop.IsCancellationRequested || target != market) return;
            int feeds = market.Healthy;
            int missing = Market.Categories.Length - feeds;
            var quotes = market.Quotes.Count;
            var checkedAt = market.Oldest?.ToLocalTime().ToString("MMM d, HH:mm");
            bool busy = refreshing == market && missing > 0;
            priceStatus.ForeColor = busy ? Grey : missing > 0 ? Gold : Mint;
            priceStatus.Text = busy ? $"poe.ninja    /    Loading {settings.League} prices..." :
                quotes <= 1 ? "No market prices. Check your connection and league. Retrying in the background." :
                missing > 0 ? $"poe.ninja    /    {quotes} prices    /    {missing} categories offline or out of date. Hover for details." :
                $"poe.ninja    /    {quotes} prices    /    Checked {checkedAt}    /    1 divine = {Divine()}";
            hints.SetToolTip(priceStatus, market.Errors.Count == 0
                ? "Quotes refresh hourly. Cached prices expire after one day."
                : string.Join(Environment.NewLine, market.Errors.Select(kv => $"{kv.Key}    {kv.Value}")));
            if (!showIslands) RenderResults();
            if (session is { } s && overlay.Visible && overlay.ShowingPrices && last?.Rows.Count > 0 && !scanning && Game.Foreground() == s.Game)
                overlay.Present(s.Game.Bounds, Matcher.Price(last.Rows, market));
        }

        string Divine() => market.Quotes.TryGetValue("divineorb", out var div) ? Market.Ex(div.Each) : "unavailable";
    }

    private void ToggleGuide()
    {
        showIslands = !showIslands;
        showAll = showIslands && last?.IsIsland != true;
        search.Clear();
        RenderResults();
    }

    private void ExampleOrRatings()
    {
        if (!showIslands || last?.IsIsland != true)
        {
            if (File.Exists(sample)) OpenScreenshot(sample, true);
            else ShowGuide();
            return;
        }
        showAll = !showAll;
        search.Clear();
        RenderResults();
    }

    private void RenderResults()
    {
        if (market == null) return;
        foreach (var column in priceColumns) column.Visible = !showIslands;
        foreach (var column in islandColumns) column.Visible = showIslands;
        expeditions.Text = showIslands ? "Prices" : last?.IsIsland == true ? "Island scan" : "Expeditions";
        bool islandScan = showIslands && last?.IsIsland == true;
        example.Text = islandScan ? showAll ? "Last scan" : "All ratings" :
            File.Exists(sample) ? "Try example" : "How to use";
        searchTitle.Text = showIslands ? "Find a rating" : "Find a price";
        search.AccessibleName = showIslands ? "Find an Expedition rating" : "Find a price by item name";
        search.PlaceholderText = showIslands ? "Rumour, map, effect, boss, saga or grade" : "Item name or stack, e.g. 6x Armourer's Scrap";
        if (showIslands)
        {
            bool guide = showAll || !islandScan || search.Text.Trim().Length > 0;
            var matches = guide ? Expeditions.Search(search.Text) : last!.Rumours;
            int rated = matches.Count(r => r.Match != null);
            summary.Text = guide ? $"Expedition ratings    /    {rated} of {Expeditions.All.Length}" :
                $"Island Rumours    /    {rated} of {matches.Length} rated";
            results.UpdateRumours(matches, guide);
            if (!scanning)
            {
                string message = guide ? "Search by name or type a grade such as A+. Hover over a row for its category." :
                    matches.Any(r => r.Uncertain || r.Match == null) ? "Check rows marked with a question mark. Type the rumour above to look it up." :
                    matches.Length == 1 ? "Hover over the rumour to see what the reader found." :
                    "The highest grade is highlighted. Hover over a rumour to see what the reader found.";
                footer.Text = message;
                hints.SetToolTip(footer, message);
            }
            return;
        }
        if (!scanning && priceHint != null)
        {
            footer.Text = priceHint;
            hints.SetToolTip(footer, priceHint);
        }
        var (query, count) = Matcher.Search(search.Text);
        if (query.Length > 0 || last == null || last.IsIsland)
        {
            var quotes = market.Quotes.Where(kv => kv.Key.Contains(query)).Select(kv =>
                new Reading(kv.Value.Name, kv.Value.Name, count));
            if (query.Length > 0) quotes = Matcher.FindGems(query, count).Concat(quotes).DistinctBy(r => r.Key);
            var matches = quotes.OrderByDescending(r => r.Key.StartsWith(query)).ThenBy(r => r.Name)
                .Select(r => market.Price(Rectangle.Empty, r)).ToArray();
            summary.Text = query.Length == 0 ? "League prices" : matches.Length == 1 ? "1 match" : $"{matches.Length} matches";
            results.UpdateRows(matches, true);
            ShowActions(matches);
            return;
        }
        var priced = Matcher.Price(last.Rows, market);
        int asks = priced.Count(r => r.Ask != null);
        summary.Text = priced.Length == 0 ? $"{sourceLabel}    /    No rewards found" :
            asks == priced.Length ? $"{priced.Length} gems    /    {asks} saved asks" :
            asks > 0 ? $"{priced.Length} rewards    /    {priced.Count(r => r.Total != null)} quotes    /    {asks} asks" :
            priced.All(r => r.Read.GemKind != null && r.Quote == null) ? $"{priced.Length} gems    /    Check trade listings" :
            $"{sourceLabel}    /    {priced.Count(r => r.Total != null)} of {priced.Length} priced";
        results.UpdateRows(priced, false);
        ShowActions(priced);
    }

    private const string GemHint = "Double-click a gem for trade listings at all levels. Right-click to save an asking price for 24 hours.";
    private void ShowActions(Reward[] rows)
    {
        if (rows.Any(r => r.Read.GemKind != null))
        {
            footer.Text = GemHint;
            hints.SetToolTip(footer, GemHint);
        }
    }

    private void State()
    {
        pause.Text = enabled ? "Pause" : "Resume";
        hotkey.Text = settings.Key + "  ▾";
        scanTitle.Text = enabled ? "Runeshape Combinations or Island Rumours" : "Scanning paused";
        hint.Text = enabled ? $"Press {settings.Key} to scan once. Press again after scrolling or changing islands." :
            "Resume to use the shortcuts in Path of Exile 2.";
        tray.Text = enabled ? $"Runeshape Lens  |  {settings.Key} to scan once" : "Runeshape Lens  |  Paused";
        tray.ContextMenuStrip!.Items[1].Text = pause.Text;
        if (!scanning && last == null && !showIslands)
            footer.Text = priceHint = ScreenshotHint;
        foreach (ToolStripMenuItem item in shortcuts.Items) item.Checked = item.Text == settings.Key.ToString();
    }

    private void Toggle()
    {
        enabled = !enabled;
        if (!enabled) Disarm();
        State();
    }

    private void Disarm()
    {
        Dismiss();
        if (registered) Native.UnregisterHotKey(Handle, Native.HotkeyId);
        if (singleRegistered) Native.UnregisterHotKey(Handle, Native.SingleId);
        registered = singleRegistered = false;
        foreground = null;
    }

    private void Dismiss()
    {
        if (session == null) return;
        session = null;
        Native.WatchMouse(0);
        overlay.Hide();
    }

    private void Tick()
    {
        if (!enabled) return;
        var active = Game.Foreground();
        if (foreground != active)
        {
            Disarm();
            if (active != null)
            {
                foreground = active;
                registered = Native.RegisterHotKey(Handle, Native.HotkeyId, 0x4000, settings.Key);
                singleRegistered = Native.RegisterHotKey(Handle, Native.SingleId, 0x4004, settings.Key);
                if (!registered)
                {
                    footer.Text = $"{settings.Key} is in use. Click the gold button to choose another key.";
                    tray.ShowBalloonTip(4000, "Shortcut unavailable", footer.Text, ToolTipIcon.Warning);
                }
                else if (!singleRegistered) footer.Text = $"Shift+{settings.Key} is in use. Press {settings.Key} to scan.";
            }
        }
        if (session is { } s && (Environment.TickCount64 > s.Until ||
            (Native.GetAsyncKeyState(Keys.Escape) & 0x8000) != 0)) Dismiss();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && enabled &&
            ((m.WParam == Native.HotkeyId && registered) || (m.WParam == Native.SingleId && singleRegistered)))
        {
            if (!scanning && Game.Foreground() is Game game && foreground == game) ScanGame(game);
            return;
        }
        if (m.Msg == Native.WM_INPUT && session != null && Native.Dismisses(m.LParam)) Dismiss();
        base.WndProc(ref m);
    }

    private void ScanGame(Game game)
    {
        bool clear = overlay.Visible;
        Dismiss();
        if (clear) Native.DwmFlush();
        session = new(game, Environment.TickCount64 + 20_000);
        Native.WatchMouse(Handle);
        try
        {
            var image = game.Capture();
            overlay.Present(game.Bounds, [], "Reading the screen...");
            _ = RunScan(image, "In game", session);
        }
        catch (Exception ex)
        {
            footer.Text = "Capture failed. " + ex.Message;
            if (Game.Foreground() == game) overlay.Present(game.Bounds, [], "Capture failed. Try borderless windowed mode.");
            else Dismiss();
        }
    }

    private const string ScreenshotHint = "Drop a screenshot here or press Ctrl+V to paste one. Minimize to keep the shortcut active.";

    private async Task RunScan(Bitmap image, string origin, Session? target = null)
    {
        long current = ++revision;
        scanning = true;
        search.Clear();
        summary.Text = "Reading the screen...";
        footer.Text = $"{origin}    /    {image.Width} × {image.Height}    /    {reader.Engine}";
        var timer = Stopwatch.StartNew();
        var names = market.Quotes.Values.Select(q => q.Name).ToArray();
        Scan scan;
        using (image)
        {
            try { scan = await Task.Run(() => reader.ScanAsync(image, new Matcher(names))); }
            catch (Exception ex) { scan = new([], $"Couldn't read the image. {ex.Message}"); }
        }
        if (current != revision || stop.IsCancellationRequested) return;
        scanning = false;
        DisplayScan(scan, origin, $"{scan.Message}    /    {timer.ElapsedMilliseconds} ms");
        if (target is not Session s || session != target) return;
        if (Game.Foreground() != s.Game) { Dismiss(); return; }
        if (!scan.IsIsland && scan.Rows.Count == 0)
        {
            session = s with { Until = Environment.TickCount64 + 5000 };
            overlay.Present(s.Game.Bounds, [], scan.Message);
        }
        else ShowLabels(s.Game, scan);
    }

    private void DisplayScan(Scan scan, string origin, string timing)
    {
        last = scan;
        showIslands = scan.IsIsland;
        showAll = false;
        sourceLabel = origin;
        priceHint = scan.IsIsland ? ScreenshotHint : scan.Rows.Count == 0 ? scan.Message :
            scan.Rows.Any(r => r.Read.Carries.Length > 0) ?
            "Gold slots count from the left. Their runes carry over to later explosions. Hover for details." :
            $"{timing}    /    Hover over a reward to check the original text.";
        RenderResults();
    }

    private void ShowLabels(Game game, Scan scan)
    {
        if (scan.IsIsland) overlay.PresentIsland(game.Bounds, scan.Rumours);
        else overlay.Present(game.Bounds, Matcher.Price(scan.Rows, market));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        stop.Cancel();
        focusTimer.Stop();
        marketTimer.Stop();
        Disarm();
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            focusTimer.Dispose();
            marketTimer.Dispose();
            overlay.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            shortcuts.Dispose();
            leagues.Dispose();
            hints.Dispose();
            http.Dispose();
            stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
