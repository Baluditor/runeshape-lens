namespace RuneshapeLens;

internal record Destination(string Name, string Map, string Effect, string Grade, string Kind = "Island")
{
    internal string Key { get; } = Matcher.Key(Name);
    internal string SearchText { get; } = Matcher.Key($"{Name} {Map} {Effect} {Kind}");
    internal int Rank => Grade switch { "S+" => 7, "A+" => 6, "A" => 5, "B+" => 4, "B" => 3, "C" => 2, "D" => 1, _ => 0 };
    internal Color Accent => Grade switch
    {
        "S+" => Palette.Gold,
        "A+" or "A" => Palette.Mint,
        "B+" or "B" => Color.FromArgb(155, 201, 255),
        "D" => Color.FromArgb(245, 158, 143),
        _ => Palette.Grey
    };
}

internal record Rumour(Rectangle Bounds, string Raw, Destination? Match, bool Uncertain = false)
{
    internal string Label => Match?.Name ?? (Raw.Length == 0 ? "Unreadable rumour" : Raw);
    internal string Grade => Match == null ? "?" : Match.Grade + (Uncertain ? "?" : "");
    internal static int Best(IEnumerable<Rumour> rows) =>
        rows.Where(r => !r.Uncertain).Select(r => r.Match?.Rank ?? 0).DefaultIfEmpty().Max();
}

internal static class Expeditions
{
    // Sheet1 A3:D33, checked 2026-12-17. Use the game spelling for saga items.
    internal static readonly Destination[] All =
    [
        new("Fallen Stars", "Moor", "Runestones", "S+"),
        new("Cold as ice", "Frigid Bluffs", "Old Expedition", "A+"),
        new("Nothing to drink", "Stagnant Basin", "Oil", "A"),
        new("Endless Cliffs", "Craggy Peninsula", "Rarity / Rogue Exiles", "A"),
        new("Sulphite!", "Scorched Cay", "Increased rarity", "A"),
        new("Unknown ruins", "Exhumed Ruins", "Precursor Leylines", "B"),
        new("Something fishy", "Bleached Shoals", "Gold", "B"),
        new("It's warm", "Lush Island", "Exp / Beyond / Hoards", "B"),
        new("Bleak and awful", "Barren Atoll", "Strongbox", "B"),
        new("It's dry at least", "Sloughed Gully", "Monster effectiveness", "D"),
        new("Wild roaming free", "Grazed Prairie", "Azmeri Spirits", "D"),

        new("Reflective waters", "Lake of Kalandra", "Ring bases", "A", "Unique"),
        new("All that glitters", "Castaway", "Gold", "A", "Unique"),
        new("Almost paradise", "Untainted Paradise", "Experience", "C", "Unique"),
        new("A good fellow", "Moment of Zen", "Seer", "C", "Unique"),

        new("Origin of the Fall", "Obscure Island", "Olroth", "A", "Boss"),
        new("Stardrinker", "Secluded Temple", "Uhtred", "A", "Boss"),
        new("Last to fall", "Mournful Cliffside", "Vorana", "B", "Boss"),
        new("End of the circle", "Sprawling Jungle", "Medved", "B", "Boss"),

        new("Aldur's Saga", "", "Buffs expeditions (gamble)", "S+", "Saga"),
        new("Olroth's Saga", "Obscure Island", "Boss node", "A", "Saga"),
        new("Uhtred's Saga", "Secluded Temple", "Boss node", "B+", "Saga"),
        new("Medved's Saga", "Strange Jungle", "Boss node", "B+", "Saga"),
        new("Vorana's Saga", "Mournful Cliffside", "Boss node", "B+", "Saga")
    ];

    private static readonly Dictionary<string, Destination> Sagas = All.Where(r => r.Kind == "Saga").ToDictionary(r => r.Key);

    internal static Destination? Saga(Reading read) => read.Approximate ? null : Sagas.GetValueOrDefault(read.Key);

    internal static Rumour[] Search(string input)
    {
        string query = Matcher.Key(input).Replace("medhed", "medved").Replace("praire", "prairie");
        string grade = input.Trim().ToUpperInvariant();
        bool byGrade = All.Any(r => r.Grade == grade);
        return All.Where(r => byGrade ? r.Grade == grade : r.SearchText.Contains(query))
            .Select(r => new Rumour(Rectangle.Empty, r.Name, r)).ToArray();
    }

    private static string Normalize(string raw)
    {
        var key = Matcher.Key(raw.ToLowerInvariant().Replace('ø', 'o')).Replace("medhed", "medved");
        if (key.EndsWith("saga")) key = key[..^4];
        return key;
    }

    // The handwritten n often looks like a w and the tail of g like a q.
    private static string Handwriting(string key) => key.Replace('w', 'n').Replace('y', 'n').Replace('q', 'g')
        .Replace('0', 'o').Replace('5', 's').Replace('9', 's').Replace('1', 'l').Replace("rn", "m");

    private static readonly (Destination Entry, string Key, string Folded)[] Names = All.Select(entry =>
    {
        var key = Normalize(entry.Name);
        if (entry.Kind == "Saga") key = key[..^1];
        return (entry, key, Handwriting(key));
    }).ToArray();

    internal static Rumour Identify(Rectangle bounds, IEnumerable<string> readings)
    {
        var votes = new List<(Destination Entry, string Raw, double Error)>();
        string fallback = "";
        foreach (var raw in readings)
        {
            string key = Normalize(raw);
            if (key.Length is < 4 or > 28 || key.Contains("logbook") || key.Contains("consumes")) continue;
            if (key.Length > Matcher.Key(fallback).Length) fallback = raw;
            string folded = Handwriting(key);
            foreach (var (candidate, normal, simple) in Names)
            {
                if (candidate.Kind == "Saga")
                {
                    if (key == normal || key == normal + "s") votes.Add((candidate, raw, 0));
                    continue;
                }
                if (Math.Abs(key.Length - normal.Length) > normal.Length * .35) continue;
                double error = Math.Min(Matcher.Distance(key, normal), Matcher.Distance(folded, simple) + .25) / normal.Length;
                if (error <= .35) votes.Add((candidate, raw, error));
            }
        }

        // A close reading can stand on its own. Weaker ones need corroboration
        // from another rendering and a clear lead over the next suggestion.
        var choices = votes.GroupBy(v => v.Entry)
            .Select(group => group.OrderBy(v => v.Error).ToArray())
            .Where(a => a[0].Error <= .22 || a.Length >= 2)
            .OrderBy(a => a[0].Error).ToArray();
        if (choices.Length == 0 || (choices.Length > 1 && choices[1][0].Error - choices[0][0].Error < .12))
            return new(bounds, fallback, null);
        var best = choices[0][0];
        return new(bounds, best.Raw, best.Entry, best.Error > .22);
    }
}
