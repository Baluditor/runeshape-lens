using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace RuneshapeLens;

internal static class Palette
{
    internal static readonly Color Ink = Color.FromArgb(16, 20, 26);
    internal static readonly Color Surface = Color.FromArgb(25, 31, 39);
    internal static readonly Color Raised = Color.FromArgb(35, 43, 53);
    internal static readonly Color Rule = Color.FromArgb(49, 60, 72);
    internal static readonly Color White = Color.FromArgb(239, 242, 245);
    internal static readonly Color Grey = Color.FromArgb(170, 182, 198);
    internal static readonly Color Gold = Color.FromArgb(241, 199, 125);
    internal static readonly Color Mint = Color.FromArgb(122, 232, 190);
    internal static readonly Color Pine = Color.FromArgb(24, 55, 51);

    internal static Font Face(float size, bool bold = false) => new(bold ? "Segoe UI Semibold" : "Segoe UI",
        size, FontStyle.Regular, GraphicsUnit.Pixel);

    internal static void Word(Graphics g, string text, Font font, Color color, RectangleF area, bool right = false)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = right ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(text, font, brush, area, format);
    }

    internal static void Emblem(Graphics g, float x, float y, float side)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(side / 48, side / 48);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var gold = new Pen(Gold, 3) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Gold);
        g.DrawPolygon(gold, new Point[] { new(24, 2), new(44, 24), new(24, 46), new(4, 24) });
        g.DrawLines(gold, new Point[] { new(24, 3), new(24, 13), new(34, 24), new(24, 35), new(24, 45) });
        g.DrawLines(gold, new Point[] { new(24, 13), new(14, 24), new(24, 35) });
        g.FillPolygon(fill, new Point[] { new(24, 19), new(28, 24), new(24, 29), new(20, 24) });
        g.Restore(state);
    }
}

internal sealed partial class Overlay : Form
{
    internal record TagLine(Rectangle Box, Reward Reward, bool Best);
    private TagLine[] tags = [];
    internal bool ShowingPrices => tags.Length > 0;
    private string? notice;
    private static readonly Color Mask = Color.FromArgb(255, 0, 255);
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00080000 | 0x00000080 | 0x00000020;
            return cp;
        }
    }

    internal Overlay()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = TransparencyKey = Mask;
        DoubleBuffered = true;
    }

    internal static TagLine[] LayoutRows(Size client, Reward[] rewards)
    {
        if (rewards.Length == 0) return [];
        int median = rewards.Select(r => r.Bounds.Width).Order().ElementAt(rewards.Length / 2);
        double scale = Math.Clamp(median / 656.0, .76, 1.65);
        int slots = rewards.Max(r => r.Read.Carries.Length);
        int carryWidth = Math.Max(324, (slots + 1) / 2 * 124 + 12);
        int width = (int)((slots > 0 ? 202 + carryWidth : 258) * scale);
        int height = (int)(49 * scale);
        int right = rewards.Max(r => r.Bounds.Right);
        int x = right + (int)(40 * scale);
        if (x + width > client.Width)
        {
            int left = rewards.Min(r => r.Bounds.Left) - 6;
            if (left >= width) x = left - width;
            else if (slots > 0 && client.Width - right - 6 >= 316 * scale)
            {
                x = Math.Min(x, client.Width - (int)(316 * scale));
                width = client.Width - x;
            }
            else
            {
                x = 0;
                width = Math.Min(width, client.Width);
            }
        }
        decimal? best = rewards.Where(r => !r.Cached && !r.Read.Approximate).Max(r => r.Total);
        return rewards.Select(r => new TagLine(new Rectangle(x,
            Math.Clamp(r.Bounds.Top + (r.Bounds.Height - height) / 2, 0, Math.Max(0, client.Height - height)), width, height),
            r, best > 0 && r.Total == best && !r.Cached && !r.Read.Approximate)).ToArray();
    }

    internal void Present(Rectangle client, Reward[] rewards, string? message = null)
    {
        var layout = LayoutRows(client.Size, rewards);
        islands = [];
        notice = message;
        var rect = layout.Length == 0
            ? new Rectangle(client.Width / 2 - Math.Min(540, client.Width) / 2,
                Math.Max(10, client.Height / 7), Math.Min(540, client.Width), 66)
            : layout.Select(t => t.Box).Aggregate(Rectangle.Union);
        tags = layout.Select(t => t with { Box = new Rectangle(t.Box.Left - rect.X, t.Box.Top - rect.Y,
            t.Box.Width, t.Box.Height) }).ToArray();
        ShowAt(client, rect);
    }

    private void ShowAt(Rectangle client, Rectangle rect)
    {
        rect.Offset(client.Location);
        Bounds = rect;
        if (!Visible) Show();
        // Setting Form.TopMost during handle creation can take focus on the first scan.
        const uint noActivate = 0x10, noMove = 2, noSize = 1;
        Native.SetWindowPos(Handle, -1, 0, 0, 0, 0, noActivate | noMove | noSize);
        Invalidate();
        Update();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        if (notice != null)
        {
            g.Clear(Palette.Ink);
            Palette.Emblem(g, 14, (Height - 36) / 2, 36);
            using var font = Palette.Face(16, true);
            using var brush = new SolidBrush(Palette.White);
            using var format = new StringFormat { LineAlignment = StringAlignment.Center };
            g.DrawString(notice, font, brush, new Rectangle(64, 3, Width - 76, Height - 6), format);
        }
        foreach (var tag in tags) PaintTag(g, tag);
        foreach (var tag in islands) PaintIsland(g, tag);
    }

    internal static void PaintTag(Graphics g, TagLine tag)
    {
        var (box, reward, best) = tag;
        float s = box.Height / 49f;
        Color accent = reward.Cached || reward.Read.Approximate || reward.Total == null ? Palette.Gold
            : best ? Palette.Mint : Palette.White;
        using var bg = new SolidBrush(best ? Palette.Pine : Palette.Ink);
        using var bar = new SolidBrush(best ? Palette.Mint : reward.Total == null ? Palette.Gold : Palette.Rule);
        g.FillRectangle(bg, box);
        g.FillRectangle(bar, box.Left, box.Top, Math.Max(3, 4 * s), box.Height);
        using var price = Palette.Face(20 * s, true);
        using var smaller = Palette.Face(13 * s);
        float priceWidth = box.Width;
        if (reward.Read.Carries.Length > 0)
        {
            priceWidth = Math.Min(202 * s, box.Width - 136 * s);
            PaintCarries(g, new RectangleF(box.Left + priceWidth, box.Top, box.Width - priceWidth, box.Height),
                reward.Read.Carries, s);
        }
        var area = new RectangleF(box.Left + 13 * s, box.Top + s, priceWidth - 24 * s, 25 * s);
        var saga = Expeditions.Saga(reward.Read);
        string extra = saga != null ? saga.Grade + (saga.Map == "" ? " · Gamble" : " · Saga") :
            reward.Ask != null ? reward.Ask.Stamp :
            reward.Read.Approximate ? "Check name" : reward.Cached ? "Cached" :
            reward.Quote == null && reward.Read.GemKind != null ? "Trade in Lens" :
            reward.Detail != "" ? reward.Detail : best ? "Highest" : "";
        float detailWidth = extra.Length == 0 ? 0 : g.MeasureString(extra, smaller).Width;
        Palette.Word(g, reward.Price, price, accent, area with { Width = area.Width - detailWidth });
        Palette.Word(g, extra, smaller, saga?.Accent ?? accent, area, true);
        Palette.Word(g, reward.Read.Label, smaller, Palette.Grey,
            area with { Y = area.Y + 24 * s, Height = 20 * s });
    }

    private static void PaintCarries(Graphics g, RectangleF area, Carry[] runes, float s)
    {
        using var rule = new Pen(Palette.Rule, s);
        g.DrawLine(rule, area.Left, area.Top + 6 * s, area.Left, area.Bottom - 6 * s);
        using var badge = new SolidBrush(Color.FromArgb(74, 58, 34));
        using var number = Palette.Face(12 * s, true);
        using var name = Palette.Face(14 * s, true);
        using var effect = Palette.Face(13 * s);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var gold = new SolidBrush(Palette.Gold);
        int columns = (runes.Length + 1) / 2;
        float cell = (area.Width - 12 * s) / columns;
        for (int i = 0; i < runes.Length; i++)
        {
            var rune = runes[i];
            float x = area.Left + 11 * s + i % columns * cell;
            float y = area.Top + area.Height / 2 + (runes.Length == 1 ? 0 : i < columns ? -10.5f : 10.5f) * s;
            var tile = new RectangleF(x, y - 8 * s, 18 * s, 16 * s);
            g.FillRectangle(badge, tile);
            g.DrawString(rune.Slot.ToString(), number, gold, tile, center);
            var label = new RectangleF(x + 25 * s, y - 10 * s, cell - 30 * s, 20 * s);
            Palette.Word(g, rune.Name, name, Palette.Gold, label);
            if (columns == 1 && label.Width >= 255 * s)
                Palette.Word(g, rune.Effect, effect, Palette.White,
                    label with { X = label.X + 94 * s, Width = label.Width - 94 * s });
        }
    }
}
