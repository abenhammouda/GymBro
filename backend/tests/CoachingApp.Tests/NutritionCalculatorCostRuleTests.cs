using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>Règle coût : chemin gratuit d'abord, quota juste avant l'appel Gemini, un appel = une ligne de journal.</summary>
public class NutritionCalculatorCostRuleTests : IDisposable
{
    private const string QuinoaJson =
        "{\"canonical_en\":\"quinoa cooked\",\"canonical_fr\":\"quinoa cuit\",\"confidence\":0.9," +
        "\"kcal_per_100g\":120,\"protein_per_100g\":4.4,\"carbs_per_100g\":21,\"fat_per_100g\":1.9}";

    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    private NutritionCalculatorService Build(FakeHttpHandler handler) => new(
        _t.Db, TestDb.Normalizer(handler), _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Aliment_en_cache_positif_ne_consomme_pas_de_quota_et_n_appelle_pas_Gemini()
    {
        var coach = _t.AddCoach();
        var food = _t.AddFood("chicken breast cooked", "blanc de poulet cuit", kcal: 165, p: 31, c: 0, f: 3.6m);
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "poulet grille", NutritionFoodId = food.NutritionFoodId, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("Poulet grillé", 200, coach.CoachId);

        Assert.False(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(330m, r.Calories);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Cache_negatif_repond_echec_sans_quota_ni_Gemini()
    {
        var coach = _t.AddCoach();
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "azerty", NutritionFoodId = null, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("azerty", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Correspondance_CIQUAL_directe_ne_consomme_pas_de_quota_et_n_appelle_pas_Gemini()
    {
        var coach = _t.AddCoach();
        _t.AddFood("white rice cooked", "riz blanc cuit", kcal: 130, p: 2.7m, c: 28, f: 0.3m);
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("riz blanc cuit", 150, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(195m, r.Calories);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Cache_et_CIQUAL_fonctionnent_meme_quand_le_quota_est_epuise()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        _t.AddFood("white rice cooked", "riz blanc cuit");
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("riz blanc cuit", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Quota_epuise_Gemini_n_est_pas_appele_aucun_cache_negatif_et_le_resultat_le_signale()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.True(r.QuotaExhausted);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync()); // rien d'ecrit
    }

    [Fact]
    public async Task Un_appel_reel_ecrit_exactement_une_ligne_AiUsageLog_et_met_le_resultat_en_cache()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("quinoa", 200, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(240m, r.Calories);
        Assert.Equal(1, handler.CallCount);
        var log = await _t.Db.AiUsageLogs.SingleAsync();
        Assert.Equal(coach.CoachId, log.CoachId);
        Assert.Equal(AiFeature.FoodMacros, log.Feature);
        Assert.True(log.Success);
        Assert.Equal("gemini-3.5-flash-lite", log.Model);
        var cache = await _t.Db.FoodAliasCaches.SingleAsync();
        Assert.Equal("quinoa", cache.NormalizedInput);
        Assert.NotNull(cache.NutritionFoodId);
    }

    [Fact]
    public async Task Le_second_calcul_du_meme_aliment_passe_par_le_cache_sans_nouvelle_consommation()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(QuinoaJson);
        var svc = Build(handler);

        await svc.CalculateAsync("quinoa", 100, coach.CoachId);
        var second = await svc.CalculateAsync("Quinoa", 50, coach.CoachId);

        Assert.False(second.Failed);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Deux_ingredients_de_meme_nom_normalise_donnent_un_seul_appel_et_une_seule_consommation()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var results = await Build(handler).CalculateManyAsync(
            new[] { ("Quinoa", 100m), ("  quinoa ", 50m), ("QUINOA", 200m) }, coach.CoachId);

        Assert.Equal(3, results.Count);
        Assert.All(results, r => Assert.False(r.Failed));
        Assert.Equal(new decimal?[] { 120m, 60m, 240m }, results.Select(r => r.Calories).ToArray()); // quantites respectees
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
        Assert.Equal(1, await _t.Db.FoodAliasCaches.CountAsync());
    }

    [Fact]
    public async Task Accents_et_casse_sont_dedoublonnes_dans_CalculateMany()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        await Build(handler).CalculateManyAsync(new[] { ("Épinards", 100m), ("epinards", 100m) }, coach.CoachId);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Ingredients_differents_font_un_appel_chacun_et_le_quota_epuise_en_cours_de_route_bloque_la_suite()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 99); // il reste 1 appel
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var results = await Build(handler).CalculateManyAsync(
            new[] { ("quinoa", 100m), ("lentilles", 100m), ("lentilles", 50m) }, coach.CoachId);

        Assert.False(results[0].Failed);
        Assert.True(results[1].QuotaExhausted);
        Assert.True(results[2].QuotaExhausted);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
        Assert.DoesNotContain(await _t.Db.FoodAliasCaches.ToListAsync(), c => c.NormalizedInput == "lentilles");
    }

    [Fact]
    public async Task Gemini_en_echec_ligne_Success_false_et_pas_de_cache_negatif()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Failing(System.Net.HttpStatusCode.InternalServerError);

        var r = await Build(handler).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(1, handler.CallCount);
        var log = await _t.Db.AiUsageLogs.SingleAsync();
        Assert.False(log.Success);
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
    }

    [Fact]
    public async Task Apres_un_echec_Gemini_l_appel_reste_compte_dans_le_quota()
    {
        var coach = _t.AddCoach();
        await Build(FakeHttpHandler.Failing()).CalculateAsync("quinoa", 100, coach.CoachId);

        var s = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(1, s.Used);
    }

    [Fact]
    public async Task Entree_non_reconnue_confiance_faible_met_en_cache_negatif_une_seule_fois()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(
            "{\"canonical_en\":\"\",\"canonical_fr\":\"\",\"confidence\":0,\"kcal_per_100g\":null,\"protein_per_100g\":null,\"carbs_per_100g\":null,\"fat_per_100g\":null}");
        var svc = Build(handler);

        var r1 = await svc.CalculateAsync("xkcdqwerty", 100, coach.CoachId);
        var r2 = await svc.CalculateAsync("xkcdqwerty", 100, coach.CoachId);

        Assert.True(r1.Failed);
        Assert.True(r2.Failed);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
        var cache = await _t.Db.FoodAliasCaches.SingleAsync();
        Assert.Null(cache.NutritionFoodId);
    }

    [Fact]
    public async Task Nom_vide_ou_quantite_nulle_ne_consomme_rien()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var results = await Build(handler).CalculateManyAsync(new[] { ("   ", 100m), ("quinoa", 0m) }, coach.CoachId);

        Assert.All(results, r => Assert.True(r.Failed));
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Le_quota_d_un_autre_coach_n_empeche_pas_l_appel()
    {
        var a = _t.AddCoach();
        var b = _t.AddCoach();
        _t.AddUsage(b.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("quinoa", 100, a.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Le_quota_du_mois_precedent_ne_bloque_pas_l_appel()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 10, 20), 100);
        var handler = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(handler).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(1, handler.CallCount);
    }
}
