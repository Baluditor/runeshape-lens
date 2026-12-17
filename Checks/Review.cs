using RuneshapeLens;
using System.Drawing.Text;

internal static class Review
{
    internal static void Icon()
    {
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        using var output = new BinaryWriter(File.Create("lens.ico"));
        output.Write(new byte[] { 0, 0, 1, 0, (byte)sizes.Length, 0 });
        var frames = new List<byte[]>();
        int offset = 6 + 16 * sizes.Length;
        foreach (var size in sizes)
        {
            using var image = new Bitmap(size, size);
            using var g = Graphics.FromImage(image);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var ink = new SolidBrush(Palette.Ink);
            g.FillEllipse(ink, 0, 0, size - 1, size - 1);
            Palette.Emblem(g, size * .075f, size * .075f, size * .85f);
            using var data = new MemoryStream();
            image.Save(data, System.Drawing.Imaging.ImageFormat.Png);
            frames.Add(data.ToArray());
            output.Write(new byte[] { (byte)size, (byte)size, 0, 0, 1, 0, 32, 0 });
            output.Write((int)data.Length);
            output.Write(offset);
            offset += (int)data.Length;
        }
        foreach (var frame in frames) output.Write(frame);
    }

    internal static void Render(string path, bool testShortcut)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var dir = Path.Combine(Path.GetTempPath(), "Runeshape-Checks");
        Directory.CreateDirectory(dir);
        using var form = new Dashboard(offline: true)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-9000, -9000), ShowInTaskbar = false
        };
        form.Shown += async (_, _) =>
        {
            try
            {
                var list = form.Controls.OfType<Results>().Single();
                bool ManualHint() => form.Controls.OfType<Label>().Any(l => l.Text.Contains("to scan once"));
                Tests.Expect(ManualHint(), "Manual scan shortcut shown on launch");
                form.Controls.OfType<Button>().Single(b => b.Text == "Pause").PerformClick();
                Tests.Expect(!ManualHint() && form.Controls.OfType<Label>().Any(l => l.Text == "Scanning paused"),
                    "Pause disables the shortcuts");
                form.Controls.OfType<Button>().Single(b => b.Text == "Resume").PerformClick();
                Tests.Expect(ManualHint(), "Resume restores the manual shortcut");
                Save("initial");
                form.OpenScreenshot(path, true);
                for (int i = 0; i < 100 && !form.Controls.OfType<Label>().Any(l =>
                    l.Text.Contains("rated") || l.Text.Contains("priced") || l.Text.Contains("gems    /")); i++)
                    await Task.Delay(50);
                await Task.Delay(120);
                Console.WriteLine($"Review {list.Items.Count} rows {form.Size}");
                var previousRumours = list.Rumours;
                var previousRows = list.Rows.Select(r => r.Read.Label).ToArray();
                var previousCarries = list.Rows.SelectMany(r => r.Read.Carries).ToArray();
                var scanHeight = list.ItemHeight;
                bool hasCarries = previousCarries.Length > 0;
                if (hasCarries)
                    Tests.Expect(list.Rows.Select((r, i) => r.Read.Carries.All(c =>
                        list.Items[i]!.ToString()!.Contains(c.Label))).All(ok => ok), "Slot names in the results list");
                bool island = previousRumours.Length > 0;
                Tests.Expect(previousRows.Length > 0 || island, "Recognized a list");
                Save("desktop");
                Tests.Expect(Game.FromWindow(form.Handle) == null, "Don't treat the price window as the game");
                form.Text = "Path of Exile 2";
                Tests.Expect(Game.FromWindow(form.Handle) is Game match && match.Window == form.Handle &&
                    match.Bounds.Size == form.ClientSize && match.Bounds.Location == form.PointToScreen(Point.Empty),
                    "Read the client title, size and monitor offset");
                form.Text = "Runeshape Lens";
                if (testShortcut)
                {
                    Tests.Expect(Native.RegisterHotKey(form.Handle, Native.HotkeyId, 0x4000, Keys.F10), "Register F10");
                    Tests.Expect(Native.RegisterHotKey(form.Handle, Native.SingleId, 0x4004, Keys.F10), "Register Shift+F10");
                    Tests.Expect(Native.UnregisterHotKey(form.Handle, Native.SingleId), "Release Shift+F10");
                    Tests.Expect(Native.UnregisterHotKey(form.Handle, Native.HotkeyId), "Release F10");
                }
                using var overlay = new Overlay();
                var previous = Native.GetForegroundWindow();
                var screen = new Rectangle(-9000, -9000, 2560, 1440);
                overlay.Present(screen, [], "Reading rewards...");
                var middle = Native.GetForegroundWindow();
                void Present()
                {
                    if (island) overlay.PresentIsland(screen, list.Rumours);
                    else overlay.Present(screen, list.Rows);
                }
                Present();
                Tests.Expect(overlay.Visible && Native.IsWindowVisible(overlay.Handle) && !overlay.ShowInTaskbar, "Overlay visibility");
                Tests.Expect(Native.GetForegroundWindow() == previous && middle == previous, "Overlay never takes focus");
                const int style = 0x08080028;
                Tests.Expect((Native.GetWindowLong(overlay.Handle, -20) & style) == style, "Topmost click-through window");
                int right = island ? list.Rumours.Max(r => r.Bounds.Right) : list.Rows.Max(r => r.Bounds.Right);
                int left = island ? list.Rumours.Min(r => r.Bounds.Left) : list.Rows.Min(r => r.Bounds.Left);
                Tests.Expect(overlay.Bounds.Left > screen.Left + right || overlay.Bounds.Right < screen.Left + left, "Row alignment");
                overlay.Hide();
                Tests.Expect(!Native.IsWindowVisible(overlay.Handle), "Hide labels");
                Present();
                Tests.Expect(overlay.Visible && Native.GetForegroundWindow() == previous, "Second scan preserves focus");
                overlay.Hide();
                var search = form.Controls.OfType<TextBox>().Single();
                void Press(string title) => form.Controls.OfType<Button>().Single(b => b.Text == title).PerformClick();
                if (!island) Press("Expeditions");
                else Press("All ratings");
                Tests.Expect(list.Rumours.Length == 24 && list.Rows.Length == 0, "Full reference");
                if (hasCarries) Tests.Expect(list.ItemHeight < scanHeight, "No extra lines on the ratings list");
                Save("ratings");
                search.Text = "Uhtred";
                Tests.Expect(list.Rumours.Select(r => r.Grade).SequenceEqual(["A", "B+"]), "Boss and saga");
                search.Text = "S+";
                Tests.Expect(list.Rumours.Length == 2, "Exact tier filter");
                search.Clear();
                if (island)
                {
                    Press("Last scan");
                    Tests.Expect(list.Rumours.SequenceEqual(previousRumours), "Restore island scan");
                    search.Text = "sulphite";
                    Tests.Expect(list.Items.Count == 1, "Find one rumour");
                    search.Clear();
                    Tests.Expect(list.Rumours.SequenceEqual(previousRumours), "Clear rumour search");
                }
                Press("Prices");
                search.Text = "6x armou";
                Tests.Expect(list.Rows.Any(r => r.Read is { Name: "Armourer's Scrap", Count: 6 }), "Stack lookup");
                Tests.Expect(list.Rows.All(r => r.Read.Carries.Length == 0), "No carry slots in price searches");
                search.Clear();
                if (!island) Tests.Expect(list.Rows.Select(r => r.Read.Label).SequenceEqual(previousRows), "Restore last scan after search");
                if (hasCarries) Tests.Expect(scanHeight == list.ItemHeight &&
                    list.Rows.SelectMany(r => r.Read.Carries).SequenceEqual(previousCarries), "Restore the scanned slots");
                search.Text = "Skyfall";
                Tests.Expect(list.Rows.Any(r => r.Read.Name == "Skyfall" && r.Read.GemKind == "Skill"), "Gem lookup");
                search.Clear();
                if (island)
                {
                    Press("Island scan");
                    Tests.Expect(list.Rumours.SequenceEqual(previousRumours), "Restore rumours after price search");
                }
                Console.WriteLine($"{Tests.Count} UI checks passed");
                using var image = new Bitmap(path);
                int minWidth = island ? 0 : Overlay.LayoutRows(new Size(8192, image.Height), list.Rows).Max(t => t.Box.Right);
                using var preview = new Bitmap(Math.Max(image.Width, minWidth), image.Height);
                using var g = Graphics.FromImage(preview);
                g.Clear(Palette.Ink);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawImageUnscaled(image, 0, 0);
                foreach (var tag in Overlay.LayoutRows(preview.Size, list.Rows)) Overlay.PaintTag(g, tag);
                foreach (var tag in Overlay.LayoutIsland(preview.Size, list.Rumours)) Overlay.PaintIsland(g, tag);
                preview.Save(Path.Combine(dir, "overlay.png"));

                void Save(string name)
                {
                    using var bmp = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                    bmp.Save(Path.Combine(dir, name + ".png"));
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.ExitCode = 1;
            }
            finally { form.Close(); }
        };
        Application.Run(form);
    }
}
