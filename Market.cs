using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RuneshapeLens;

internal static class Files
{
    internal static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Runeshape Lens");
    internal static readonly string Original = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PoeAncientsPriceHelper");

    internal static T? Read<T>(string file)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(file)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return default; }
    }

    internal static void Write<T>(string file, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data));
        File.Move(temp, file, true);
    }
}

internal record Quote(string Name, decimal Each, DateTimeOffset Checked);

internal sealed class Market(string league, string directory, HttpClient http)
{
    internal static readonly string[] Categories = ["Currency", "Runes", "Verisium", "UncutGems", "Expedition"];
    internal const string Api = "https://poe.ninja/poe2/api/economy/";
    internal static HttpClient NewClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        }) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RuneshapeLens/1.0 (personal desktop tool)");
        return client;
    }

    internal record Feed(DateTimeOffset Checked, DateTimeOffset Next, string? ETag, Dictionary<string, decimal> Values);
    private readonly Dictionary<string, Feed> feeds = new();
    private readonly Dictionary<string, DateTimeOffset> retries = new();
    private readonly string folder = Path.Combine(directory,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(league)))[..16]);
    private DateTimeOffset blockedUntil;
    private Dictionary<string, GemAsk> asks = new();
    public string League => league;
    public Dictionary<string, string> Errors { get; } = new();
    public Dictionary<string, Quote> Quotes { get; private set; } = new();
    public DateTimeOffset? Oldest => feeds.Values.Select(f => (DateTimeOffset?)f.Checked).Min();
    public int Healthy => Categories.Count(c => feeds.TryGetValue(c, out var f) &&
        Fresh(f.Checked) && !Errors.ContainsKey(c));
    internal static bool Fresh(DateTimeOffset time) => DateTimeOffset.UtcNow - time < TimeSpan.FromMinutes(61);
    private string Cache(string type) => Path.Combine(folder, type + ".json");

    public void Load()
    {
        asks = Files.Read<Dictionary<string, GemAsk>>(Cache("GemAsks")) ?? new();
        foreach (var type in Categories)
        {
            var f = Files.Read<Feed>(Cache(type));
            if (f is { Values.Count: > 0 } && f.Checked <= DateTimeOffset.UtcNow.AddMinutes(1)
                && f.Values.All(pair => pair.Value > 0 && !string.IsNullOrWhiteSpace(pair.Key)))
                feeds[type] = f;
        }
        Reindex();
    }

    internal Reward Price(Rectangle bounds, Reading read)
    {
        var quote = read.UniqueCategory ? null : Quotes.GetValueOrDefault(read.Key);
        var ask = quote == null && read.GemKind != null && !read.Approximate
            ? asks.GetValueOrDefault(read.Key) : null;
        return new(bounds, read, quote, ask?.Current == true ? ask : null);
    }

    internal void SaveAsk(Reading read, GemAsk? ask)
    {
        if (read.GemKind == null || read.Name == null || read.Approximate) return;
        var next = new Dictionary<string, GemAsk>(asks);
        if (ask == null) next.Remove(read.Key);
        else next[read.Key] = ask;
        Files.Write(Cache("GemAsks"), next);
        asks = next;
    }

    private void Reindex()
    {
        var book = new Dictionary<string, Quote>();
        foreach (var f in feeds.Values)
        {
            if (DateTimeOffset.UtcNow - f.Checked > TimeSpan.FromDays(1)) continue;
            foreach (var (name, value) in f.Values)
                book[Matcher.Key(name)] = new(name, value, f.Checked);
        }
        book["exaltedorb"] = new("Exalted Orb", 1, DateTimeOffset.UtcNow);
        Quotes = book;
    }

    private static decimal Value(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var n) && n.ValueKind == JsonValueKind.Number &&
        n.TryGetDecimal(out var amount) && amount > 0 ? amount : 0;

    internal static Dictionary<string, decimal> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var core = root.GetProperty("core");
        var primary = core.GetProperty("primary").GetString();
        var rates = core.GetProperty("rates");
        decimal factor = primary == "exalted" ? 1 : Value(rates, "exalted");
        if (factor <= 0 || string.IsNullOrWhiteSpace(primary))
            throw new InvalidDataException("Missing exalted rate");
        var values = new Dictionary<string, decimal>();
        var names = new Dictionary<string, string>();
        foreach (var item in root.GetProperty("items").EnumerateArray())
            if (item.GetProperty("id").GetString() is string id &&
                item.GetProperty("name").GetString() is string name && name.Trim().Length > 0)
                names[id] = name;

        foreach (var row in root.GetProperty("lines").EnumerateArray())
        {
            if (row.GetProperty("id").GetString() is not string id || !names.TryGetValue(id, out var name)) continue;
            var price = Value(row, "primaryValue");
            if (price == 0) continue;
            var rate = Value(rates, id);
            values[name] = id == primary ? factor : rate > 0 ? factor / rate : price * factor;
        }
        if (values.Count == 0) throw new InvalidDataException("No quotes");
        return values;
    }

    // Each category has its own deadline. A failed request never overwrites a usable feed.
    public async Task RefreshAsync(CancellationToken token, Action? updated = null)
    {
        Reindex();
        foreach (string type in Categories)
        {
            var now = DateTimeOffset.UtcNow;
            if (now < blockedUntil) break;
            feeds.TryGetValue(type, out var old);
            if (old?.Next > now || retries.GetValueOrDefault(type) > now) continue;
            var url = $"{Api}exchange/current/overview?league={Uri.EscapeDataString(league)}&type={type}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (old?.ETag is string etag) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            try
            {
                using var response = await http.SendAsync(request, token);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var retry = response.Headers.RetryAfter;
                    blockedUntil = retry?.Date ?? now.Add(retry?.Delta ?? TimeSpan.FromMinutes(30));
                    Errors[type] = "Rate limited";
                    break;
                }
                var expiry = response.Headers.CacheControl?.MaxAge ?? TimeSpan.Zero;
                var next = now.Add(expiry > TimeSpan.FromHours(1) ? expiry : TimeSpan.FromHours(1));
                Feed feed;
                if (response.StatusCode == HttpStatusCode.NotModified && old != null)
                    feed = old with { Checked = now, Next = next };
                else
                {
                    response.EnsureSuccessStatusCode();
                    var values = Parse(await response.Content.ReadAsStringAsync(token));
                    response.Headers.TryGetValues("ETag", out var tags);
                    feed = new(now, next, tags?.FirstOrDefault(), values);
                }
                feeds[type] = feed;
                Errors.Remove(type);
                Reindex();
                Files.Write(Cache(type), feed);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Errors[type] = ex switch
                {
                    OperationCanceledException => "Timed out",
                    HttpRequestException { StatusCode: { } code } => $"HTTP {(int)code}",
                    _ => ex.Message
                };
                retries[type] = now.AddMinutes(5);
            }
            updated?.Invoke();
        }
    }

    internal static string Ex(decimal value) =>
        value < .01m ? "<0.01 ex" : value.ToString(value >= 100 ? "#,0.#" : "0.##", CultureInfo.InvariantCulture) + " ex";
}
