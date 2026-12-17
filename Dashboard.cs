using System.Drawing.Text;
using System.Runtime.InteropServices;
using static RuneshapeLens.Palette;

namespace RuneshapeLens;

internal sealed class Results : ListBox
{
    internal Reward[] Rows { get; private set; } = [];
    internal Rumour[] Rumours { get; private set; } = [];
    private decimal? best;
    private int bestGrade;
    private readonly ToolTip hint = new();
    private int hovered = -1;
    private int rowHeight = 35;
    internal Results()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        BackColor = Surface;
        ForeColor = White;
        ItemHeight = 35;
        AccessibleName = "Reward prices";
        MouseMove += (_, e) =>
        {
            var n = IndexFromPoint(e.Location);
            if (n == hovered) return;
            hovered = n;
            if (n >= 0 && n < Rumours.Length)
            {
                var island = Rumours[n];
                string text = island.Match is { } m ? $"{m.Kind}    /    {m.Name}    /    {m.Grade}\n{m.Map}    {m.Effect}" :
                    "No match. Type the rumour in the search box.";
                if (island.Raw != island.Label && island.Raw != "") text += "\nRead as " + island.Raw;
                hint.SetToolTip(this, text);
                return;
            }
            if (n < 0 || n >= Rows.Length) { hint.SetToolTip(this, ""); return; }
            var row = Rows[n];
            string info = row.Read.Raw;
            foreach (var rune in row.Read.Carries)
                info += $"\nGold slot {rune.Slot}    {rune.Name} · {rune.Explanation}";
            if (Expeditions.Saga(row.Read) is { } saga) info += $"\nSaga rating    {saga.Grade}    {saga.Map}    {saga.Effect}";
            if (row.Read.GemKind != null)
                info += "\nDouble-click for trade listings across levels. Right-click to record an ask.";
            if (row.Ask != null) info += $"\nListed at {row.Ask.Format(1)} on {row.Ask.Seen.LocalDateTime:g}. Expires after 24 hours.";
            hint.SetToolTip(this, info);
        };
    }

    internal void UpdateRows(Reward[] items, bool search)
    {
        Rows = items;
        Rumours = [];
        AccessibleName = "Reward prices";
        best = search ? null : items.Where(r => !r.Cached && !r.Read.Approximate).Max(r => r.Total);
        Fill(items.Select(r => $"{r.Read.Label}   {r.Price}   {CarryLine(r)}"));
    }

    private static string CarryLine(Reward row) => string.Join("      ",
        row.Read.Carries.Select(c => row.Read.Carries.Length <= 2 ? c.Detail : c.Label));

    internal void UpdateRumours(Rumour[] items, bool guide)
    {
        Rumours = items;
        Rows = [];
        AccessibleName = "Expedition ratings";
        bestGrade = guide || items.Count(r => r.Match != null && !r.Uncertain) < 2 ? 0 : Rumour.Best(items);
        Fill(items.Select(r => $"{r.Grade}   {r.Label}   {r.Match?.Map}   {r.Match?.Effect}"));
    }

    private void Fill(IEnumerable<string> lines)
    {
        hovered = -1;
        hint.SetToolTip(this, "");
        BeginUpdate();
        Items.Clear();
        rowHeight = Rows.Any(r => r.Read.Carries.Length > 0) ? 54 : 35;
        ItemHeight = LogicalToDeviceUnits(rowHeight);
        foreach (var line in lines) Items.Add(line);
        EndUpdate();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = LogicalToDeviceUnits(rowHeight);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Rows.Length + Rumours.Length) return;
        var island = Rumours.Length > 0 ? Rumours[e.Index] : null;
        bool high = island != null ? !island.Uncertain && island.Match?.Rank == bestGrade :
            best > 0 && Rows[e.Index].Total == best && !Rows[e.Index].Cached && !Rows[e.Index].Read.Approximate;
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var state = g.Save();
        g.TranslateTransform(0, e.Bounds.Top);
        float s = DeviceDpi / 96f;
        g.ScaleTransform(s, s);
        var fill = high ? Pine : e.State.HasFlag(DrawItemState.Selected) ? Raised : Surface;
        using var bg = new SolidBrush(fill);
        using var border = new Pen(Rule);
        using var normal = Face(14);
        using var strong = Face(15, true);
        using var small = Face(12, true);
        float h = ItemHeight / s;
        g.FillRectangle(bg, 0, 0, Width / s, h);
        g.DrawLine(border, 0, h - 1, Width / s, h - 1);
        if (island != null)
        {
            var m = island.Match;
            Word(g, island.Grade, strong, island.Uncertain ? Gold : m?.Accent ?? Grey, new(14, 0, 50, h));
            Word(g, island.Label, high ? strong : normal, high ? Mint : White, new(73, 0, 169, h));
            Word(g, m?.Map ?? "", normal, White, new(254, 0, 164, h));
            Word(g, m?.Effect ?? "Check the name", normal, high ? White : Grey, new(430, 0, 234, h));
            g.Restore(state);
            return;
        }
        var r = Rows[e.Index];
        if (r.Read.Carries.Length > 0)
        {
            Word(g, "CARRIES", small, Gold, new(14, 27, 60, 21));
            if (r.Read.Carries.Length <= 2)
            {
                for (int i = 0; i < r.Read.Carries.Length; i++)
                {
                    var rune = r.Read.Carries[i];
                    float x = 78 + i * 295;
                    Word(g, rune.Label, normal, Gold, new(x, 27, 106, 21));
                    Word(g, rune.Effect, normal, high ? White : Grey, new(x + 110, 27, 182, 21));
                }
            }
            else Word(g, CarryLine(r), normal, high ? White : Grey, new(78, 27, 585, 21));
            h = 29;
        }
        Color accent = high ? Mint : r.Cached || r.Read.Approximate || r.Quote == null ? Gold : White;
        string amount = r.Read.Count is int count ? $"{count}×" : "?";
        string name = r.Read.Name ?? r.Read.Raw;
        if (r.Read.Approximate) name += "  ?";
        Word(g, amount, strong, high ? Mint : Grey, new(14, 0, 42, h));
        if (Expeditions.Saga(r.Read) is { } saga)
        {
            Word(g, name, normal, high ? Mint : White, new(61, 0, 192, h));
            Word(g, saga.Grade + (saga.Map == "" ? " · Gamble" : " · Saga"), small, saga.Accent, new(258, 0, 112, h));
        }
        else Word(g, name, normal, high ? Mint : White, new(61, 0, 318, h));
        Word(g, high ? "BEST" : r.Ask != null ? r.Ask.Stamp : r.Cached ? "CACHED" : r.Read.GemKind != null ? "TRADE" : "",
            small, accent, new(375, 0, 67, h), true);
        Word(g, r.Ask?.Format(1) ?? (r.Quote == null ? "" : Market.Ex(r.Quote.Each)), normal, Grey, new(450, 0, 97, h), true);
        Word(g, r.Quote != null && r.Read.Count == null ? "Qty ?" : r.Price,
            strong, accent, new(550, 0, 109, h), true);
        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) hint.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed partial class Dashboard : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    private readonly Results results = new();
    private readonly TextBox search = new();
    private readonly ToolTip hints = new();
    private readonly Label summary, scanTitle, hint, footer, priceStatus, searchTitle;
    private readonly Label[] priceColumns, islandColumns;
    private readonly Button leagueButton, pause, hotkey, example, expeditions;
    private readonly ContextMenuStrip leagues = new(), shortcuts = new();
    private readonly NotifyIcon tray = new();
    private readonly string sample = Path.Combine(Files.Original, "current", "docs", "calibrate.png");

    internal Dashboard(bool minimized = false, bool offline = false)
    {
        SuspendLayout();
        Font = Face(14);
        BackColor = Ink;
        ForeColor = White;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        int height = Screen.PrimaryScreen!.WorkingArea.Height * 96 / DeviceDpi >= 770 ? 350 : 245;
        ClientSize = new Size(740, 366 + height);
        Text = "Runeshape Lens";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        KeyPreview = true;
        AllowDrop = true;
        DoubleBuffered = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath!) ?? SystemIcons.Application;
        Caption("Runeshape Lens", 74, 15, 265, 44, 25, White, true);
        leagueButton = ActionButton(settings.League + "   ▾", 349, 21, 253, 35, () =>
            leagues.Show(leagueButton!, 0, leagueButton!.Height));
        pause = ActionButton("Pause", 614, 21, 102, 35, Toggle);
        hints.SetToolTip(leagueButton, "Choose a poe.ninja league");

        hotkey = ActionButton(settings.Key + "  ▾", 40, 92, 102, 49, () =>
            shortcuts.Show(hotkey!, 0, hotkey!.Height), true);
        hints.SetToolTip(hotkey, "Change the in-game shortcut");
        hotkey.Font = Face(19, true);
        scanTitle = Caption("", 160, 88, 540, 27, 17, White, true, Surface);
        hint = Caption("", 160, 116, 544, 25, 14, Grey, false, Surface);
        hints.SetToolTip(hint, "Shift plus the selected key also takes one snapshot.");
        summary = Caption("Last scan", 24, 176, 287, 34, 16, White, true);
        expeditions = ActionButton("Expeditions", 318, 176, 132, 34, ToggleGuide);
        example = ActionButton("Try example", 460, 176, 118, 34, ExampleOrRatings);
        ActionButton("Open image...", 588, 176, 128, 34, Browse);
        searchTitle = Caption("Find a price", 36, 223, 94, 37, 14, White, true, Raised);
        search.PlaceholderText = "Item name or stack, e.g. 6x Armourer's Scrap";
        search.AccessibleName = "Find a price by item name";
        search.BackColor = Raised;
        search.ForeColor = White;
        search.BorderStyle = BorderStyle.None;
        search.Font = Face(15);
        search.Bounds = new Rectangle(146, 231, 524, 24);
        Controls.Add(search);
        var clear = ActionButton("×", 677, 223, 39, 37, () => search.Clear());
        clear.Font = Face(19);
        hints.SetToolTip(clear, "Clear search");
        priceColumns = [
            Caption("QTY", 38, 265, 42, 30, 11, Grey, true),
            Caption("REWARD", 85, 265, 320, 30, 11, Grey, true),
            Caption("EACH", 474, 265, 97, 30, 11, Grey, true),
            Caption("STACK", 583, 265, 100, 30, 11, Grey, true)
        ];
        priceColumns[2].TextAlign = priceColumns[3].TextAlign = ContentAlignment.MiddleRight;
        islandColumns = [
            Caption("RATING", 38, 265, 53, 30, 11, Grey, true),
            Caption("RUMOUR / SAGA", 97, 265, 169, 30, 11, Grey, true),
            Caption("MAP", 278, 265, 164, 30, 11, Grey, true),
            Caption("EFFECT / BOSS", 454, 265, 230, 30, 11, Grey, true)
        ];
        foreach (var column in islandColumns) column.Visible = false;
        results.Bounds = new(24, 295, 692, height);
        Controls.Add(results);
        InitGemActions();
        footer = Caption("", 24, 302 + height, 692, 26, 13, Grey);
        priceStatus = Caption("", 24, 328 + height, 692, 24, 13, Mint);
        hints.AutoPopDelay = 16000;
        ConfigureTray();
        ResumeLayout(true);

        search.TextChanged += (_, _) => RenderResults();
        DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) OpenScreenshot(files[0]);
        };
        KeyDown += DashboardKey;
        Shown += (_, _) =>
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            results.ItemHeight = LogicalToDeviceUnits(35);
            if (minimized) Hide();
            Start(offline);
        };
    }

    private Label Caption(string text, int x, int y, int width, int height, int size, Color color,
        bool bold = false, Color? bg = null)
    {
        var label = new Label
        {
            Text = text, Bounds = new Rectangle(x, y, width, height), Font = Face(size, bold),
            ForeColor = color, BackColor = bg ?? Ink, TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false, AutoEllipsis = true
        };
        Controls.Add(label);
        label.BringToFront();
        return label;
    }

    private Button ActionButton(string text, int x, int y, int width, int height, Action click, bool primary = false)
    {
        var button = new Button
        {
            Text = text, Bounds = new Rectangle(x, y, width, height), Font = Face(14, true),
            ForeColor = primary ? Ink : White, BackColor = primary ? Gold : Raised, Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => click();
        Controls.Add(button);
        button.BringToFront();
        return button;
    }

    private void ConfigureTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show results", null, (_, _) => RestoreWindow());
        menu.Items.Add("Pause", null, (_, _) => Toggle());
        menu.Items.Add("How to use Lens", null, (_, _) => { RestoreWindow(); ShowGuide(); });
        if (typeof(Dashboard).Assembly.GetManifestResourceInfo("Notices.txt") != null)
            menu.Items.Add("Third-party notices", null, (_, _) => { RestoreWindow(); ShowNotices(); });
        menu.Items.Add("Exit", null, (_, _) => Close());
        tray.ContextMenuStrip = menu;
        tray.Icon = Icon;
        tray.DoubleClick += (_, _) => RestoreWindow();
        tray.Visible = true;
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
    }

    internal void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    private void ShowGuide()
    {
        MessageBox.Show(this,
            "1. Check your league in the top right. Leave Lens open or minimize it to the tray.\n\n" +
            "2. In Path of Exile 2, open Runeshape Combinations or hover over an island until you see Island Rumours. Use the English game interface.\n\n" +
            $"3. Press {settings.Key} once. Press it again after scrolling or changing islands. Esc clears the labels.\n\n" +
            "Green marks the highest confirmed value. Gold slot numbers show which runes carry forward.\n\n" +
            "Double-click the gold diamond by the clock to review your results. Closing Lens turns off the shortcut.",
            "How to use Runeshape Lens", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ShowNotices()
    {
        using var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("Notices.txt")!;
        using var reader = new StreamReader(stream);
        using var dialog = new Form
        {
            Text = "Runeshape Lens  /  Third-party notices", StartPosition = FormStartPosition.CenterParent,
            ClientSize = LogicalToDeviceUnits(new Size(650, 440)), Icon = Icon
        };
        dialog.Controls.Add(new TextBox
        {
            Multiline = true, Dock = DockStyle.Fill, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = reader.ReadToEnd().ReplaceLineEndings(), MaxLength = 0, BackColor = Surface, ForeColor = White
        });
        dialog.ShowDialog(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        float scale = DeviceDpi / 96f;
        using var band = new SolidBrush(Surface);
        using var field = new SolidBrush(Raised);
        using var line = new Pen(Rule);
        e.Graphics.FillRectangle(band, 24 * scale, 76 * scale, 692 * scale, 81 * scale);
        e.Graphics.FillRectangle(field, 24 * scale, 223 * scale, 692 * scale, 37 * scale);
        e.Graphics.DrawLine(line, 129 * scale, 230 * scale, 129 * scale, 252 * scale);
        Emblem(e.Graphics, 24 * scale, 16 * scale, 42 * scale);
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open a game screenshot", Filter = "Screenshots|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenScreenshot(dialog.FileName);
    }

    private void DashboardKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { search.Clear(); ActiveControl = null; }
        if (e.Control && e.KeyCode == Keys.F) { search.Focus(); search.SelectAll(); e.SuppressKeyPress = true; }
        if (e.Control && e.KeyCode == Keys.V)
        {
            try
            {
                if (Clipboard.GetImage() is not Image source) return;
                using (source) _ = RunScan(new Bitmap(source), "Clipboard");
                e.SuppressKeyPress = true;
            }
            catch (Exception ex) { footer.Text = ex.Message; }
        }
    }

    internal void OpenScreenshot(string path, bool demo = false)
    {
        try
        {
            using var image = Image.FromFile(path);
            _ = RunScan(new Bitmap(image), demo ? "Example" : "Image");
        }
        catch (Exception) { footer.Text = "Couldn't open the image. Choose a PNG, JPG or BMP screenshot."; }
    }
}
