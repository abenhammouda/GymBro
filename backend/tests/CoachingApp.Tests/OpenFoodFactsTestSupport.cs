using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using CoachingApp.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>Outillage B-005 : fausses réponses Open Food Facts et fabrique des services. Aucun réseau.</summary>
public static class OffFake
{
    public const string BaseUrl = "https://off.invalid"; // jamais résolu : tout passe par un faux handler

    public const string QuinoaJson = NutritionCalculatorCostRuleTestsData.QuinoaJson;

    /// <summary>Un produit au format réel d'Open Food Facts. Les valeurs peuvent être des nombres ou des chaînes.</summary>
    public static Dictionary<string, object?> Product(
        string? name, object? kcal = null, object? prot = null, object? carb = null, object? fat = null,
        string? nameFr = null, double? completeness = 0.8, bool omitKcal = false, bool omitProt = false,
        bool omitCarb = false, bool omitFat = false)
    {
        var nutriments = new Dictionary<string, object?>();
        if (!omitKcal) nutriments["energy-kcal_100g"] = kcal ?? 350;
        if (!omitProt) nutriments["proteins_100g"] = prot ?? 8;
        if (!omitCarb) nutriments["carbohydrates_100g"] = carb ?? 77;
        if (!omitFat) nutriments["fat_100g"] = fat ?? 1;
        var p = new Dictionary<string, object?>
        {
            ["brands"] = "Marque",
            ["countries_tags"] = new[] { "en:france" },
            ["nutriments"] = nutriments
        };
        if (name != null) p["product_name"] = name;
        if (nameFr != null) p["product_name_fr"] = nameFr;
        if (completeness != null) p["completeness"] = completeness;
        return p;
    }

    public static string Json(params Dictionary<string, object?>[] products) =>
        JsonSerializer.Serialize(new
        {
            count = products.Length, page = 1, page_count = products.Length, page_size = 10, products
        });

    public static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Handler qui répond avec ce JSON à chaque recherche.</summary>
    public static FakeHttpHandler Returning(string json) => new(_ => Ok(json));

    /// <summary>Handler qui répond « aucun produit ».</summary>
    public static FakeHttpHandler Empty() => Returning(Json());

    /// <summary>Handler qui renvoie un produit portant exactement le nom cherché (search_terms décodé).</summary>
    public static FakeHttpHandler Echo(decimal kcal = 350, decimal prot = 8, decimal carb = 77, decimal fat = 1) => new(req =>
    {
        var terms = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query)["search_terms"];
        return Ok(Json(Product(terms, kcal, prot, carb, fat)));
    });

    public static IConfiguration Config(string? userAgent = null, string? baseUrl = BaseUrl)
    {
        var d = new Dictionary<string, string?>();
        if (userAgent != null) d["OpenFoodFacts:UserAgent"] = userAgent;
        if (baseUrl != null) d["OpenFoodFacts:BaseUrl"] = baseUrl;
        return new ConfigurationBuilder().AddInMemoryCollection(d).Build();
    }

    /// <summary>Limiteur de test (jamais le limiteur statique partagé), large par défaut.</summary>
    public static RateLimiter Limiter(int permits = 1000) => OpenFoodFactsService.CreateLimiter(permits);

    public static OpenFoodFactsService Service(HttpMessageHandler handler, RateLimiter? limiter = null, IConfiguration? config = null, TimeSpan? timeout = null)
        => new(new FakeHttpClientFactory(handler), config ?? Config(), NullLogger<OpenFoodFactsService>.Instance, limiter ?? Limiter(), timeout);

    /// <summary>Service construit SANS limiteur injecté : utilise le limiteur statique de production.</summary>
    public static OpenFoodFactsService ServiceWithDefaultLimiter(HttpMessageHandler handler)
        => new(new FakeHttpClientFactory(handler), Config(), NullLogger<OpenFoodFactsService>.Instance);

    public static NutritionCalculatorService Calculator(
        TestDb t, HttpMessageHandler off, HttpMessageHandler gemini, RateLimiter? limiter = null, TimeSpan? timeout = null)
        => new(t.Db, TestDb.Normalizer(gemini), t.Quota(), NullLogger<NutritionCalculatorService>.Instance,
               Service(off, limiter, timeout: timeout));
}

/// <summary>Constante partagée avec NutritionCalculatorCostRuleTests (copie, pour ne pas toucher ce fichier).</summary>
internal static class NutritionCalculatorCostRuleTestsData
{
    public const string QuinoaJson =
        "{\"canonical_en\":\"quinoa cooked\",\"canonical_fr\":\"quinoa cuit\",\"confidence\":0.9," +
        "\"kcal_per_100g\":120,\"protein_per_100g\":4.4,\"carbs_per_100g\":21,\"fat_per_100g\":1.9}";
}

/// <summary>Handler qui ne répond jamais tant que la requête n'est pas annulée (simule un serveur qui tarde).</summary>
public sealed class HangingHttpHandler : HttpMessageHandler
{
    public int CallCount;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref CallCount);
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("inatteignable");
    }
}
