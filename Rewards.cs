using System.Text.Json;
using System.Text.RegularExpressions;

namespace RuneshapeLens;

internal record Reading(string Raw, string? Name, int? Count, bool Approximate = false, string? GemKind = null)
{
    internal string Label => Name is null ? Raw : GemKind != null && Count == 1 ? $"{GemKind}: {Name}" :
        Count is null || (Count == 1 && UniqueCategory) ? Name : $"{Count}× {Name}";
    internal bool UniqueCategory => Name?.StartsWith("Unique ", StringComparison.Ordinal) == true ||
        Name is "Rare Unique Item" or "Very Rare Unique Item";
    internal string Key => Matcher.Key(Name ?? "");
    internal bool Complete => Name != null && Count != null;
    internal Carry[] Carries { get; init; } = [];
}

internal record Reward(Rectangle Bounds, Reading Read, Quote? Quote, GemAsk? Ask = null)
{
    internal decimal? Total => Quote?.Each * Read.Count;
    internal string Price => Total is decimal n ? Market.Ex(n) :
        Quote != null ? Market.Ex(Quote.Each) + " each" :
        Ask != null ? Ask.Format(Read.Count ?? 1) :
        Read.Name != null ? "No quote" : "Check text";
    internal bool Cached => Quote != null && !Market.Fresh(Quote.Checked);
    internal string Detail => Read.Count > 1 && Quote != null ? Market.Ex(Quote.Each) + " each" : "";
}

internal sealed class Matcher
{
    internal static string Key(string value) => string.Concat(value.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit));
    private static readonly Regex Stack = new(@"(?<![a-zA-Z0-9])([1-9]\d{0,2}|[iIl|!])\s*[xX×]\s*(?=[a-zA-Z0])");
    private static readonly Regex Level = new(@"\blevel\s*([0-9]{1,2})\s*[).]?\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex GemPrefix = new(@"^(sk[il1]{3}|supp[o0]rt)(?:\s*[:;：.]\s*|\s+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly string[] Tiers = ["greater", "lesser", "perfect", "ancient", "warding"];
    private static readonly Dictionary<(string Key, int Count), string[]> Recipes = [];
    private static readonly Dictionary<string, string> Known = LoadNames();
    private static readonly HashSet<string> Supports = new[]
    {
        "Concussive Runes", "Fist of Kalguur", "Healing Runes", "Runeforged Blades",
        "Runic Extraction", "Runic Infusion", "Scouring Flame"
    }.Select(Key).ToHashSet();
    // The recipe book lists each named skill twice, with and without a level.
    private static readonly HashSet<string> Skills = Known.Keys
        .Where(k => !k.StartsWith("uncut") && !k.StartsWith("thaumaturgicflux") && Known.ContainsKey(k + "level20"))
        .SelectMany(k => new[] { k, k + "level20" }).ToHashSet();
    private readonly Dictionary<string, string> names = new(Known);

    private static Dictionary<string, string> LoadNames()
    {
        using var stream = typeof(Matcher).Assembly.GetManifestResourceStream("recipes.json")!;
        using var data = JsonDocument.Parse(stream);
        var dict = new Dictionary<string, string>();
        foreach (var row in data.RootElement.EnumerateArray())
        {
            var runes = row.EnumerateArray().Skip(2).Select(r => r.GetString()!).ToArray();
            foreach (string name in RecipeNames(row[0].GetString()!, runes))
            {
                string key = Key(name);
                dict[key] = name;
                var recipe = (key, row[1].GetInt32());
                if (!Recipes.TryAdd(recipe, runes)) Recipes[recipe] = [];
            }
        }
        return dict;
    }

    // The planner calls every equipment category "Unique". The game shows
    // the base type. Some categories share the same sequence of runes.
    private static string[] RecipeNames(string name, string[] runes) => name switch
    {
        "Rare Unique" or "Very Rare Unique" => [name + " Item"],
        "Unique" => string.Join(',', runes) switch
        {
            "Toxic,Moon,Wisdom,Cyclonic" => ["Unique Jewellery"],
            "Celestial,Sky,Cold,Wisdom" => ["Unique Ring"],
            "Celestial,Bond,Ward,Wisdom" => ["Unique Belt"],
            "Celestial,Cold,Fire,Wisdom" => ["Unique Amulet"],
            "Celestial,Enrage,Wisdom,Bloodletting" => ["Unique Sword", "Unique Talisman"],
            "Celestial,Arcane,Wisdom,Momentum" => ["Unique Staff", "Unique Wand"],
            "Celestial,Enrage,Wisdom,Tidal" => ["Unique Two Hand Mace"],
            "Celestial,Enrage,Wisdom,Momentum" => ["Unique Spear"],
            "Celestial,Protective,Wisdom,Prismatic" => ["Unique Shield"],
            "Celestial,Protective,Wisdom,Arcane" => ["Unique Focus", "Unique Sceptre"],
            "Celestial,Protective,Wisdom,Enrage" => ["Unique Quiver"],
            "Celestial,Enrage,Wisdom,Adaptive" => ["Unique Quarterstaff"],
            "Celestial,Enrage,Wisdom,Arcane" => ["Unique One Hand Mace"],
            "Celestial,Electrocuting,Wisdom,Momentum" => ["Unique Crossbow"],
            "Celestial,Vision,Wisdom,Momentum" => ["Unique Bow"],
            "Celestial,Tempest,Wisdom" => ["Unique Helmet"],
            "Celestial,Lightning,Wisdom" => ["Unique Boots", "Unique Gloves"],
            "Celestial,Prismatic,Wisdom" => ["Unique Body Armour"],
            _ => []
        },
        _ => [name]
    };

    internal static string[] Recipe(Reading read) => read.Approximate || read.Count is not int count
        ? [] : Recipes.GetValueOrDefault((read.Key, count)) ?? [];

    internal Matcher(IEnumerable<string> market)
    {
        foreach (var name in market) names[Key(name)] = name;
    }

    internal static IEnumerable<Reading> FindGems(string query, int count) =>
        Known.Where(pair => pair.Key.Contains(query) && (Skills.Contains(pair.Key) || Supports.Contains(pair.Key)))
            .Select(pair => new Reading(pair.Value, pair.Value, count, GemKind: Supports.Contains(pair.Key) ? "Support" : "Skill"));

    internal static (string Query, int Count) Search(string input)
    {
        var m = Stack.Match(input.Trim());
        return m.Success && m.Index == 0 && int.TryParse(m.Groups[1].Value, out var n)
            ? (Key(input.Trim()[m.Length..]), n) : (Key(input), 1);
    }

    internal Reading Parse(string raw)
    {
        var prefix = Stack.Match(raw);
        int? count = prefix.Success ? int.TryParse(prefix.Groups[1].Value, out var n) ? n : 1 : null;
        string text = (prefix.Success ? raw[(prefix.Index + prefix.Length)..] : raw).Trim();
        var gem = GemPrefix.Match(text);
        if (gem.Success)
        {
            bool skill = gem.Groups[1].Value.StartsWith("sk", StringComparison.OrdinalIgnoreCase);
            string kind = skill ? "Skill" : "Support";
            var pool = skill ? Skills : Supports;
            string gemKey = Key(text[gem.Length..]);
            if (pool.Contains(gemKey))
                return new(raw, Known[gemKey], count ?? 1, GemKind: kind);
            // A category label on its own cannot justify a currency price or a guessed level.
            if (gemKey.Length is >= 6 and <= 60 && !gemKey.Any(char.IsDigit) && !gemKey.Contains("level"))
            {
                var match = Closest(gemKey, pool);
                if (match != null) return new(raw, match, count ?? 1, true, kind);
            }
            return new(raw, null, null);
        }
        if (text.StartsWith("01roth", StringComparison.OrdinalIgnoreCase)) text = "Ol" + text[2..];
        var key = Key(text);
        if (key == "uniquejewelry") key = "uniquejewellery";
        if (Known.TryGetValue(key, out var category) &&
            (key.StartsWith("unique") || key is "rareuniqueitem" or "veryrareuniqueitem"))
            return new(raw, category, count ?? 1);
        // Keep unpriced level variants out of the approximate name search.
        if (key.StartsWith("uncut") || key.StartsWith("thaumaturgicflux"))
        {
            if (!Level.IsMatch(text) || !names.TryGetValue(key, out var levelled))
                return new(raw, null, count);
            return new(raw, levelled, count);
        }
        if (Skills.Contains(key) || Supports.Contains(key))
            return new(raw, Known[key], count ?? 1, GemKind: Skills.Contains(key) ? "Skill" : "Support");
        if (names.TryGetValue(key, out var exact)) return new(raw, exact, count);
        if (key.Length < 8 || key.Any(char.IsDigit) || count == null || key.Length > 60)
            return new(raw, null, count);
        var near = Closest(key, names.Keys);
        return new(raw, near, count, near != null);
    }

    private string? Closest(string key, IEnumerable<string> pool)
    {
        var limit = key.Length >= 16 ? 2 : 1;
        string? match = null;
        int best = limit + 1;
        foreach (var candidate in pool)
        {
            if (Math.Abs(candidate.Length - key.Length) > limit || candidate.Any(char.IsDigit) ||
                candidate.StartsWith("uncut") || candidate.StartsWith("thaumaturgicflux") ||
                Tiers.Any(t => key.StartsWith(t) != candidate.StartsWith(t))) continue;
            int edits = Distance(key, candidate);
            if (edits < best)
            {
                best = edits;
                match = names[candidate];
            }
            else if (edits == best) match = null;
        }
        return match;
    }

    internal static int Distance(string a, string b)
    {
        Span<int> values = stackalloc int[b.Length + 1];
        for (int j = 0; j < values.Length; j++) values[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int before = values[0];
            values[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int prev = values[j];
                values[j] = Math.Min(1 + Math.Min(values[j - 1], prev), before + (a[i - 1] == b[j - 1] ? 0 : 1));
                before = prev;
            }
        }
        return values[b.Length];
    }

    internal static Reward[] Price(IEnumerable<(Rectangle Bounds, Reading Read)> rows, Market market) =>
        rows.Select(r => market.Price(r.Bounds, r.Read)).ToArray();
}
