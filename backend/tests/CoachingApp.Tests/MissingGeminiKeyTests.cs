using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>
/// B-002 : la clé Gemini n'est plus dans appsettings.json. Clé absente ou vide : aucun appel, aucun quota,
/// aucun cache négatif, et l'application continue (pas d'exception à la construction des services).
/// </summary>
public class MissingGeminiKeyTests : IDisposable
{
    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    private static IConfiguration Config(string? key)
    {
        var values = new Dictionary<string, string?>();
        if (key != null) values["GeminiApi:ApiKey"] = key;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Services_Gemini_se_construisent_sans_cle_et_se_declarent_non_configures(string? key)
    {
        var handler = FakeHttpHandler.Returning("{}");
        var normalizer = new GeminiFoodNormalizerService(new FakeHttpClientFactory(handler), Config(key), NullLogger<GeminiFoodNormalizerService>.Instance);
        var vision = new GeminiVisionService(new FakeHttpClientFactory(handler), Config(key), NullLogger<GeminiVisionService>.Instance);

        Assert.False(normalizer.IsConfigured);
        Assert.False(vision.IsConfigured);
    }

    [Fact]
    public async Task Aliment_inconnu_sans_cle_echoue_sans_appel_ni_quota_ni_cache_negatif()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning("{}");
        var normalizer = new GeminiFoodNormalizerService(new FakeHttpClientFactory(handler), Config(""), NullLogger<GeminiFoodNormalizerService>.Instance);
        var svc = new NutritionCalculatorService(_t.Db, normalizer, _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

        var r = await svc.CalculateAsync("plat introuvable", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
    }

    [Fact]
    public async Task Aliment_CIQUAL_reste_calcule_sans_cle()
    {
        var coach = _t.AddCoach();
        _t.AddFood("white rice cooked", "riz blanc cuit", kcal: 130, p: 2.7m, c: 28, f: 0.3m);
        var handler = FakeHttpHandler.Returning("{}");
        var normalizer = new GeminiFoodNormalizerService(new FakeHttpClientFactory(handler), Config(null), NullLogger<GeminiFoodNormalizerService>.Instance);
        var svc = new NutritionCalculatorService(_t.Db, normalizer, _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

        var r = await svc.CalculateAsync("riz blanc cuit", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(130m, r.Calories);
    }
}
