using System.Net;
using Fraternitas.Data;
using Microsoft.EntityFrameworkCore;

namespace Fraternitas.Services;

public static class WeeklyFormationVerifier
{
    private const string Fixture = """
        {"date":"2026-12-27","calendar":{"id":"us"},"ordinaryForm":{
        "celebration":{"name":"The Holy Family of Jesus, Mary and Joseph","colors":["white"]},
        "season":"Christmas Time","sundayCycle":"B","readings":[
        {"kind":"first","label":"First Reading","citation":"Sirach 3:2-6, 12-14","alternatives":[{"citation":"Genesis 15:1-6; 21:1-3"}]},
        {"kind":"psalm","label":"Responsorial Psalm","citation":"Psalm 128:1-2, 3, 4-5"},
        {"kind":"second","label":"Second Reading","citation":"Colossians 3:12-21"},
        {"kind":"gospel","label":"Gospel","citation":"Luke 2:22-40"}]}}
        """;

    public static async Task VerifyAsync(IServiceProvider services)
    {
        var sunday = new DateOnly(2026, 12, 27);
        Check(WeeklyFormationService.Sunday(new DateTime(2027, 1, 2, 23, 59, 59)) == sunday, "Saturday across New Year");
        Check(WeeklyFormationService.Sunday(new DateTime(2027, 1, 3)) == sunday.AddDays(7), "Sunday rollover");
        Check(WeeklyFormationService.SupportsEmbeddedGospel("Luke 2:22-40"), "Simple Gospel");
        Check(!WeeklyFormationService.SupportsEmbeddedGospel("Luke 2:22-24, 39-40"), "Complex Gospel must use official link");
        Check(!WeeklyFormationService.SupportsEmbeddedGospel("Psalm 128:1-2"), "Psalm numbering must not be guessed");
        var parsed = WeeklyFormationService.Parse(sunday, Fixture);
        Check(parsed.Season == "Christmas Time" && parsed.Theme == "The presence of Christ" && WeeklyFormationService.Readings(parsed).Length == 4, "Parsed readings");
        Check(WeeklyFormationService.Parse(sunday, Fixture.Replace("Christmas Time", "Easter Time")).Theme == "Resurrection and renewal", "Easter Time theme");
        Check(WeeklyFormationService.Parse(sunday, Fixture.Replace("Christmas Time", "Advent")).Theme == "Hope and preparation", "Advent theme");
        Check(WeeklyFormationService.Parse(sunday, Fixture.Replace("Christmas Time", "Lent")).Theme == "Conversion and mercy", "Lent theme");
        Check(WeeklyFormationService.Readings(parsed)[0].Alternatives.Length == 1, "Alternative reading retained");
        foreach (var invalid in new[] { Fixture.Replace("2026-12-27", "2026-12-28"), Fixture.Replace("\"us\"", "\"general\""), Fixture.Replace("\"gospel\"", "\"other\"") })
        {
            try { WeeklyFormationService.Parse(sunday, invalid); throw new Exception("Invalid response accepted."); }
            catch (InvalidDataException) { }
        }
        var factory = services.GetRequiredService<IDbContextFactory<FraternityDb>>();
        var logger = services.GetRequiredService<ILogger<WeeklyFormationService>>();
        var handler = new FixtureHandler();
        var service = new WeeklyFormationService(factory, new FixtureClients(handler), logger);
        var first = await service.GetOrCreateAsync(sunday);
        Check(first?.Title == parsed.Title && handler.Calls == 1, "First fetch persisted");
        var restarted = new WeeklyFormationService(factory, new FixtureClients(handler), logger);
        var second = await restarted.GetOrCreateAsync(sunday);
        Check(second?.Title == first?.Title && handler.Calls == 1, "Persisted week reused after restart");
        await using var db = await factory.CreateDbContextAsync();
        Check(await db.WeeklyFormations.CountAsync() == 1 && await db.Readings.CountAsync() == 5, "No duplicates; Advent readings preserved");
        var edit = await db.WeeklyFormations.SingleAsync();
        edit.Theme = "Fraternity and family";
        await db.SaveChangesAsync();
        var edited = await restarted.GetOrCreateAsync(sunday);
        Check(edited?.Theme == "Fraternity and family" && handler.Calls == 1, "Administrator edits survive refresh");
        handler.Fail = true;
        var missing = await service.GetOrCreateAsync(sunday.AddDays(7));
        var retry = await service.GetOrCreateAsync(sunday.AddDays(7));
        Check(missing is null && retry is null && handler.Calls == 2, "Failed request not saved; retry throttled");
        Check(await db.WeeklyFormations.CountAsync() == 1, "Failure preserves archive");
        Console.WriteLine("Weekly formation verification passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class FixtureClients(FixtureHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = new Uri("https://thedailymissal.com/") };
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool Fail { get; set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(Fail ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            { Content = new StringContent(Fixture) });
        }
    }
}
