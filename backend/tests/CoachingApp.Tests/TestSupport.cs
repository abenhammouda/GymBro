using System.Net;
using System.Text;
using CoachingApp.Core.Entities;
using CoachingApp.Infrastructure.Data;
using CoachingApp.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>Horloge réglable pour les tests de changement de mois.</summary>
public sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now;
    public FakeClock(DateTimeOffset now) => _now = now;
    public void Set(DateTimeOffset now) => _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
}

/// <summary>Faux HttpMessageHandler : compte les requêtes, renvoie la réponse programmée. Aucun réseau.</summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    public int CallCount;
    public FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref CallCount);
        return Task.FromResult(_responder(request));
    }

    /// <summary>Réponse Gemini valide dont le texte est le JSON donné.</summary>
    public static HttpResponseMessage GeminiText(string innerJson)
    {
        var body = System.Text.Json.JsonSerializer.Serialize(new
        {
            candidates = new[] { new { content = new { parts = new[] { new { text = innerJson } } } } }
        });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    public static HttpResponseMessage Error(HttpStatusCode code) => new(code) { Content = new StringContent("{}") };

    public static FakeHttpHandler Returning(string innerJson) => new(_ => GeminiText(innerJson));
    public static FakeHttpHandler Failing(HttpStatusCode code = HttpStatusCode.InternalServerError) => new(_ => Error(code));
}

public sealed class FakeHttpClientFactory : IHttpClientFactory
{
    private readonly HttpMessageHandler _handler;
    public FakeHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
}

/// <summary>Base SQLite en mémoire (contraintes et index réellement appliqués) + horloge réglable.</summary>
public sealed class TestDb : IDisposable
{
    public static readonly DateTimeOffset DefaultNow = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    public CoachingDbContext Db { get; }
    public FakeClock Clock { get; } = new(DefaultNow);

    public TestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<CoachingDbContext>().UseSqlite(_connection).Options;
        Db = new CoachingDbContext(options);
        Db.Database.EnsureCreated(); // inclut le HasData des paliers (Starter 30 / Pro 150 / Premium 500)
    }

    public AiQuotaService Quota() => new(Db, Clock);

    public Coach AddCoach(int? tierId = null)
    {
        var coach = new Coach
        {
            Name = "Coach",
            Email = $"coach{Guid.NewGuid():N}@test.local",
            PasswordHash = "x",
            SubscriptionTierId = tierId
        };
        Db.Coaches.Add(coach);
        Db.SaveChanges();
        return coach;
    }

    public void AddUsage(int coachId, DateTime createdAtUtc, int count = 1, bool success = true)
    {
        for (var i = 0; i < count; i++)
            Db.AiUsageLogs.Add(new AiUsageLog
            {
                CoachId = coachId,
                Feature = CoachingApp.Core.Enums.AiFeature.FoodMacros,
                Model = "test",
                Success = success,
                CreatedAt = createdAtUtc
            });
        Db.SaveChanges();
    }

    public NutritionFood AddFood(string name, string? nameFr = null, decimal kcal = 100, decimal p = 10, decimal c = 20, decimal f = 5)
    {
        var food = new NutritionFood
        {
            CanonicalName = name,
            CanonicalNameFr = nameFr,
            CaloriesPer100g = kcal,
            ProteinsPer100g = p,
            CarbsPer100g = c,
            FatsPer100g = f
        };
        Db.NutritionFoods.Add(food);
        Db.SaveChanges();
        return food;
    }

    public static IConfiguration FakeConfig() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["GeminiApi:ApiKey"] = "fake-key-no-network" })
        .Build();

    public static GeminiFoodNormalizerService Normalizer(HttpMessageHandler handler)
        => new(new FakeHttpClientFactory(handler), FakeConfig(), NullLogger<GeminiFoodNormalizerService>.Instance);

    public static GeminiVisionService Vision(HttpMessageHandler handler)
        => new(new FakeHttpClientFactory(handler), FakeConfig(), NullLogger<GeminiVisionService>.Instance);

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
