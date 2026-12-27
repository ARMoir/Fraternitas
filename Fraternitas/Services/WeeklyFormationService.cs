using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fraternitas.Data;
using Microsoft.EntityFrameworkCore;

namespace Fraternitas.Services;

public sealed record WeeklyReading(string Kind, string Label, string Citation, string[] Alternatives);

public sealed class WeeklyFormationService(
    IDbContextFactory<FraternityDb> factory, IHttpClientFactory clients, ILogger<WeeklyFormationService> logger)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? failedWeek;
    private DateTime retryAfter;
    public static DateOnly Sunday(DateTime local) => DateOnly.FromDateTime(local.Date.AddDays(-(int)local.DayOfWeek));
    public static string Key(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string OfficialUrl(DateOnly date) =>
        "https://bible.usccb.org/bible/readings/" + date.ToString("MMddyy", CultureInfo.InvariantCulture) + ".cfm";

    public async Task<WeeklyFormation?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var sunday = Sunday(GroupClock.Now);
        return await GetOrCreateAsync(sunday, cancellationToken);
    }

    public async Task<WeeklyFormation?> GetOrCreateAsync(DateOnly sunday, CancellationToken token = default)
    {
        if (sunday.DayOfWeek != DayOfWeek.Sunday) throw new ArgumentException("A formation week must start Sunday.");
        var key = Key(sunday);
        await gate.WaitAsync(token);
        try
        {
            await using var db = await factory.CreateDbContextAsync(token);
            var saved = await db.WeeklyFormations.AsNoTracking().SingleOrDefaultAsync(w => w.WeekStart == key, token);
            if (saved is not null) return saved;
            if (failedWeek == key && DateTime.UtcNow < retryAfter) return null;
            try
            {
                using var client = clients.CreateClient("WeeklyReadings");
                using var response = await client.GetAsync($"api/v1/day/{key}.json?cal=us", token);
                response.EnsureSuccessStatusCode();
                var week = Parse(sunday, await response.Content.ReadAsStringAsync(token));
                db.WeeklyFormations.Add(week);
                await db.SaveChangesAsync(token);
                failedWeek = null;
                return week;
            }
            catch (Exception ex) when (!token.IsCancellationRequested && (ex is HttpRequestException or TaskCanceledException
                or JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or DbUpdateException))
            {
                logger.LogWarning(ex, "Weekly formation is unavailable for {Week}", key);
                failedWeek = key;
                retryAfter = DateTime.UtcNow.AddMinutes(5);
                return null;
            }
        }
        finally { gate.Release(); }
    }

    public async Task<WeeklyFormation?> FindAsync(string key)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.WeeklyFormations.AsNoTracking().SingleOrDefaultAsync(w => w.WeekStart == key);
    }

    public async Task<List<WeeklyFormation>> ArchiveAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.WeeklyFormations.AsNoTracking().OrderByDescending(w => w.WeekStart).ToListAsync();
    }

    public static string AccentStyle(string color) => "border-left: 5px solid " + (color switch
    {
        "green" => "#39834b",
        "red" => "#a13636",
        "purple" or "violet" => "#7850a4",
        "rose" => "#bd668b",
        _ => "#c4a04e"
    });

    public static WeeklyReading[] Readings(WeeklyFormation week) =>
        JsonSerializer.Deserialize<WeeklyReading[]>(week.ReadingsJson) ?? [];

    // Only simple Gospel ranges are handed to the existing DRA reader. Complex ranges,
    // alternatives, and Old Testament/Psalm numbering remain official reference links.
    public static bool SupportsEmbeddedGospel(string citation) =>
        Regex.IsMatch(citation, @"^(Matthew|Mark|Luke|John) \d+:\d+([-–]\d+)?$", RegexOptions.CultureInvariant);

    public static WeeklyFormation Parse(DateOnly sunday, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("date").GetString() != Key(sunday)
            || root.GetProperty("calendar").GetProperty("id").GetString() != "us")
            throw new InvalidDataException("Reading response does not match the requested date and US calendar.");
        var form = root.GetProperty("ordinaryForm");
        var celebration = form.GetProperty("celebration");
        var title = Required(celebration, "name", 200);
        var season = Required(form, "season", 80);
        var cycle = Required(form, "sundayCycle", 1);
        if (cycle is not ("A" or "B" or "C")) throw new InvalidDataException("Invalid Sunday cycle.");
        var colors = celebration.GetProperty("colors");
        var color = colors.EnumerateArray().Select(c => c.GetString()).FirstOrDefault(c =>
            c is "green" or "white" or "red" or "violet" or "purple" or "rose" or "gold") ?? "white";
        var readings = new List<WeeklyReading>();
        foreach (var item in form.GetProperty("readings").EnumerateArray())
        {
            var kind = Required(item, "kind", 30);
            var label = Required(item, "label", 100);
            var citation = Required(item, "citation", 300);
            var alternatives = new List<string>();
            if (item.TryGetProperty("alternatives", out var alt) && alt.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in alt.EnumerateArray())
                {
                    var value = a.ValueKind == JsonValueKind.String ? a.GetString()
                        : a.ValueKind == JsonValueKind.Object && a.TryGetProperty("citation", out var refValue)
                            && refValue.ValueKind == JsonValueKind.String ? refValue.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(value) && value.Length <= 300) alternatives.Add(value);
                }
            }
            readings.Add(new(kind, label, citation, alternatives.ToArray()));
            if (readings.Count > 40) throw new InvalidDataException("Unexpected reading count.");
        }
        if (!readings.Any(r => r.Kind == "gospel") || !readings.Any(r => r.Kind == "first"))
            throw new InvalidDataException("Required Sunday readings are missing.");
        var (theme, practice) = season.ToLowerInvariant() switch
        {
            var value when value.Contains("advent") => ("Hope and preparation", "Make room for Christ through silence and an act of generosity."),
            var value when value.Contains("christmas") => ("The presence of Christ", "Make time for your family and express gratitude for God's gifts."),
            var value when value.Contains("lent") && !value.Contains("holy week") => ("Conversion and mercy", "Practice reconciliation, prayer and a freely chosen act of charity."),
            var value when value.Contains("holy week") || value.Contains("triduum") => ("Christ's self-giving love", "Spend time in prayer with the Passion and serve someone in need."),
            var value when value.Contains("easter") => ("Resurrection and renewal", "Share a sign of hope with someone who needs encouragement."),
            _ => ("Discipleship in daily life", "Choose one concrete act of service and reflect on it in your daily Examen.")
        };
        return new WeeklyFormation { WeekStart = Key(sunday), Title = title, Season = season, Color = color,
            SundayCycle = cycle, Theme = theme, Practice = practice, ReadingsJson = JsonSerializer.Serialize(readings) };
    }

    private static string Required(JsonElement element, string property, int maxLength)
    {
        var value = element.GetProperty(property).GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
            throw new InvalidDataException($"Invalid reading field: {property}");
        return value;
    }
}

public sealed class WeeklyFormationWorker(WeeklyFormationService formation, ILogger<WeeklyFormationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try { await formation.GetCurrentAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Weekly formation refresh failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
