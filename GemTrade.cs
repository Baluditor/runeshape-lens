using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static RuneshapeLens.Palette;

namespace RuneshapeLens;

// A listing is an observation in the seller's currency. Keep it separate from
// exchange quotes so it can't win the stack comparison or cross gem levels.
internal record GemAsk(decimal Amount, string Unit, DateTimeOffset Seen)
{
    internal bool Current => Amount > 0 && Unit is "ex" or "regal" or "div" or "chaos" &&
        Seen <= DateTimeOffset.UtcNow && Seen > DateTimeOffset.UtcNow.AddHours(-24);
    internal string Stamp => Seen.LocalDateTime.Date == DateTime.Today ?
        $"Ask · {Seen.LocalDateTime:HH:mm}" : $"Ask · {Seen.LocalDateTime:MMM d}";
    internal string Format(int count) => (Amount * count).ToString("0.##", CultureInfo.InvariantCulture) + " " + Unit;

    internal static GemAsk? Parse(string text)
    {
        var match = Regex.Match(text.Trim().ToLowerInvariant(), @"^(\d{1,7}(?:[.,]\d{1,2})?)\s*(ex|regal|div|chaos)$");
        if (!match.Success || !decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) || value <= 0) return null;
        return new(value, match.Groups[2].Value, DateTimeOffset.UtcNow);
    }

    internal static string TradeUrl(string league, Reading gem)
    {
        string type = Regex.Replace(gem.Name!, @" \(Level \d+\)$", "");
        var data = new { query = new { status = new { option = "any" }, type }, sort = new { price = "asc" } };
        return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league)
            + "?q=" + Uri.EscapeDataString(JsonSerializer.Serialize(data));
    }
}

internal sealed partial class Dashboard
{
    private void InitGemActions()
    {
        results.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) GemAction(results.IndexFromPoint(e.Location), false);
        };
        results.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) GemAction(results.IndexFromPoint(e.Location), true);
        };
        results.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.F2)) return;
            e.SuppressKeyPress = true;
            GemAction(results.SelectedIndex, e.KeyCode == Keys.F2);
        };
    }

    private void GemAction(int index, bool edit)
    {
        if (index < 0 || index >= results.Rows.Length) return;
        var reward = results.Rows[index];
        if (reward.Read.GemKind == null || reward.Read.Name == null) return;
        try
        {
            if (!edit)
            {
                var url = GemAsk.TradeUrl(market.League, reward.Read);
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                return;
            }
            if (reward.Read.Approximate || reward.Quote != null)
            {
                footer.Text = "Only exact gem matches without an exchange price can have a saved ask.";
                return;
            }
            EditAsk(reward);
        }
        catch (Exception ex) { footer.Text = ex.Message; }
    }

    private void EditAsk(Reward reward)
    {
        using var dialog = new Form
        {
            Text = "Save an asking price", BackColor = Ink, ForeColor = White, Font = Face(14),
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ClientSize = new Size(460, 206)
        };
        var title = new Label { Text = reward.Read.Name, Font = Face(18, true), Bounds = new(20, 15, 420, 26) };
        var sub = new Label { Text = market.League + "   /   Expires after 24 hours", ForeColor = Grey, Bounds = new(20, 47, 420, 24) };
        var entry = new TextBox { Text = reward.Ask?.Format(1) ?? "", PlaceholderText = "1 ex", Bounds = new(20, 77, 420, 30) };
        var note = new Label { Text = "Enter the price per gem in ex, regal, div or chaos.", ForeColor = Grey, Bounds = new(20, 111, 422, 30) };
        var save = new Button { Text = "Save", BackColor = Gold, ForeColor = Ink, Bounds = new(340, 151, 100, 34), FlatStyle = FlatStyle.Flat };
        var clear = new Button { Text = "Remove ask", Bounds = new(20, 151, 119, 34), FlatStyle = FlatStyle.Flat, Visible = reward.Ask != null };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new(228, 151, 100, 34), FlatStyle = FlatStyle.Flat };
        GemAsk? ask = null;
        save.Click += (_, _) =>
        {
            ask = GemAsk.Parse(entry.Text);
            if (ask != null) dialog.DialogResult = DialogResult.OK;
            else { note.Text = "Use a positive price such as 1 ex or 2.5 div."; note.ForeColor = Gold; }
        };
        clear.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        dialog.Controls.AddRange([title, sub, entry, note, save, clear, cancel]);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        market.SaveAsk(reward.Read, ask);
        RenderResults();
    }
}
