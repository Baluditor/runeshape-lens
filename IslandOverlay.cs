using static RuneshapeLens.Palette;

namespace RuneshapeLens;

internal sealed partial class Overlay
{
    internal record IslandTag(Rectangle Box, Rumour Row, bool Best);
    private IslandTag[] islands = [];

    internal static IslandTag[] LayoutIsland(Size client, Rumour[] rows)
    {
        if (rows.Length == 0) return [];
        var panel = rows.Select(r => r.Bounds).Aggregate(Rectangle.Union);
        double scale = Math.Clamp(panel.Width / 522.0, .68, 1.8);
        int gap = Math.Max(2, (int)Math.Round(4 * scale));
        int height = Math.Min((int)Math.Round(50 * scale), client.Height / rows.Length - gap);
        int width = Math.Min((int)Math.Round(328 * scale), client.Width);
        int step = height + gap;
        int total = step * rows.Length - gap;
        int y = Math.Clamp(panel.Top + (panel.Height - total) / 2, 0, client.Height - total);
        int x = panel.Right + 3 * gap;
        if (x + width > client.Width)
        {
            x = panel.Left - width - 3 * gap;
            if (x < 0)
            {
                x = Math.Clamp(panel.Left + (panel.Width - width) / 2, 0, client.Width - width);
                y = client.Height - panel.Bottom >= panel.Top
                    ? Math.Min(panel.Bottom + gap, client.Height - total)
                    : Math.Max(0, panel.Top - total - gap);
            }
        }

        int best = Rumour.Best(rows);
        int rated = rows.Count(r => r.Match != null && !r.Uncertain);
        return rows.Select((row, i) => new IslandTag(new(x, y + step * i, width, height), row,
            rated > 1 && !row.Uncertain && row.Match?.Rank == best)).ToArray();
    }

    internal void PresentIsland(Rectangle client, Rumour[] rows)
    {
        var layout = LayoutIsland(client.Size, rows);
        var rect = layout.Select(t => t.Box).Aggregate(Rectangle.Union);
        notice = null;
        tags = [];
        islands = layout.Select(t => t with
        {
            Box = new Rectangle(t.Box.X - rect.X, t.Box.Y - rect.Y, t.Box.Width, t.Box.Height)
        }).ToArray();
        ShowAt(client, rect);
    }

    internal static void PaintIsland(Graphics g, IslandTag tag)
    {
        var (box, row, best) = tag;
        float s = box.Height / 50f;
        var match = row.Match;
        Color accent = row.Uncertain ? Gold : match?.Accent ?? Grey;
        using var bg = new SolidBrush(best ? Pine : Ink);
        using var bar = new SolidBrush(accent);
        using var rule = new Pen(best ? Color.FromArgb(52, 97, 82) : Rule, s);
        g.FillRectangle(bg, box);
        g.FillRectangle(bar, box.Left, box.Top, 4 * s, box.Height);
        g.DrawLine(rule, box.Left + 56 * s, box.Top + 8 * s, box.Left + 56 * s, box.Bottom - 8 * s);

        using var grade = Face((row.Grade.Length > 2 ? 18 : 23) * s, true);
        using var title = Face(16 * s, true);
        using var detail = Face(13 * s);
        using var flag = Face(11 * s, true);
        float offset = (60 * s - g.MeasureString(row.Grade, grade, 200, StringFormat.GenericTypographic).Width) / 2;
        Word(g, row.Grade, grade, accent, new(box.Left + offset, box.Top, 52 * s, box.Height));
        var area = new RectangleF(box.Left + 69 * s, box.Top + 2 * s, box.Width - 81 * s, 24 * s);
        string note = best ? "BEST" : row.Uncertain ? "CHECK" : "";
        Word(g, row.Label, title, White, area with { Width = area.Width - (note == "" ? 0 : 50 * s) });
        Word(g, note, flag, accent, area, true);
        string line = match == null ? "Check the name in Lens" :
            match.Map.Length > 0 ? $"{match.Map}  ·  {match.Effect}" : match.Effect;
        Word(g, line, detail, best ? White : Grey, area with { Y = area.Y + 22 * s, Height = 21 * s });
    }
}
