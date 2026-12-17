using System.Net;
using CoachingApp.Core.Entities;
using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>B-005 + Règle coût : Open Food Facts dans la chaîne cache → CIQUAL → OFF → quota + Gemini.</summary>
public class OpenFoodFactsResolutionTests : IDisposable
{
    private const string QuinoaJson = OffFake.QuinoaJson;

    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    private NutritionCalculatorService Build(HttpMessageHandler off, HttpMessageHandler gemini, System.Threading.RateLimiting.RateLimiter? limiter = null, TimeSpan? timeout = null)
        => OffFake.Calculator(_t, off, gemini, limiter, timeout);

    private static FakeHttpHandler RizBasmati() => OffFake.Returning(OffFake.Json(
        OffFake.Product("Riz basmati", kcal: 350, prot: 8, carb: 77, fat: 1)));

    // ---------- 1. Règle coût : chemin gratuit ----------

    [Fact]
    public async Task Aliment_trouve_chez_OFF_zero_Gemini_zero_AiUsageLog_quota_inchange_une_ligne_food_une_ligne_cache()
    {
        var coach = _t.AddCoach();
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("Riz basmati", 200, coach.CoachId);

        Assert.False(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal("OpenFoodFacts", r.Source);
        Assert.Equal(700m, r.Calories);
        Assert.Equal(16m, r.Proteins);
        Assert.Equal(154m, r.Carbs);
        Assert.Equal(2m, r.Fats);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
        Assert.Equal(0, (await _t.Quota().GetStatusAsync(coach.CoachId)).Used);

        var food = await _t.Db.NutritionFoods.SingleAsync();
        Assert.Equal("OpenFoodFacts", food.Source);
        Assert.Equal("Riz basmati", food.CanonicalName);
        Assert.Equal(r.NutritionFoodId, food.NutritionFoodId);
        var cache = await _t.Db.FoodAliasCaches.SingleAsync();
        Assert.Equal("riz basmati", cache.NormalizedInput);
        Assert.Equal(food.NutritionFoodId, cache.NutritionFoodId);
    }

    [Fact]
    public async Task Le_second_calcul_du_meme_aliment_ne_refait_ni_recherche_OFF_ni_appel_Gemini()
    {
        var coach = _t.AddCoach();
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);
        var svc = Build(off, gemini);

        await svc.CalculateAsync("riz basmati", 100, coach.CoachId);
        var second = await svc.CalculateAsync("  Riz Basmati ", 50, coach.CoachId);

        Assert.False(second.Failed);
        Assert.Equal("OpenFoodFacts", second.Source);
        Assert.Equal(175m, second.Calories);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
        Assert.Equal(1, await _t.Db.NutritionFoods.CountAsync());
        Assert.Equal(1, await _t.Db.FoodAliasCaches.CountAsync());
    }

    [Fact]
    public async Task Le_second_calcul_passe_aussi_par_le_cache_avec_un_nouveau_service_et_un_nouveau_contexte_de_requete()
    {
        var coach = _t.AddCoach();
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        await Build(off, gemini).CalculateAsync("riz basmati", 100, coach.CoachId);
        await Build(off, gemini).CalculateAsync("riz basmati", 100, coach.CoachId); // nouvelle instance (scoped)

        Assert.Equal(1, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
    }

    [Fact]
    public async Task Quota_IA_epuise_le_coach_obtient_quand_meme_ses_macros_gratuitement_via_OFF()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("riz basmati", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal("OpenFoodFacts", r.Source);
        Assert.Equal(350m, r.Calories);
        Assert.Equal(0, gemini.CallCount);
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync()); // rien d'écrit en plus
    }

    // ---------- 2. Ordre ----------

    [Fact]
    public async Task Cache_existant_passe_avant_OFF_zero_requete_OFF()
    {
        var coach = _t.AddCoach();
        var food = _t.AddFood("white rice cooked", "riz blanc cuit", kcal: 130, p: 2.7m, c: 28, f: 0.3m);
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "riz basmati", NutritionFoodId = food.NutritionFoodId, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("riz basmati", 100, coach.CoachId);

        Assert.Equal(130m, r.Calories);
        Assert.Equal(0, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
    }

    [Fact]
    public async Task Cache_negatif_existant_passe_avant_OFF_zero_requete_OFF()
    {
        var coach = _t.AddCoach();
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "azerty", NutritionFoodId = null, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var off = OffFake.Echo();

        var r = await Build(off, FakeHttpHandler.Returning(QuinoaJson)).CalculateAsync("azerty", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.Equal(0, off.CallCount);
    }

    [Fact]
    public async Task CIQUAL_passe_avant_OFF_zero_requete_OFF()
    {
        var coach = _t.AddCoach();
        _t.AddFood("white rice cooked", "riz blanc cuit", kcal: 130, p: 2.7m, c: 28, f: 0.3m);
        var off = OffFake.Echo();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("riz blanc cuit", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(130m, r.Calories);
        Assert.Equal(0, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task OFF_sans_resultat_Gemini_est_appele_et_consomme_une_unite_comme_avant()
    {
        var coach = _t.AddCoach();
        var off = OffFake.Empty();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("quinoa", 200, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal("Gemini", r.Source);
        Assert.Equal(240m, r.Calories);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(1, gemini.CallCount);
        var log = await _t.Db.AiUsageLogs.SingleAsync();
        Assert.True(log.Success);
        Assert.Equal(1, (await _t.Quota().GetStatusAsync(coach.CoachId)).Used);
    }

    [Fact]
    public async Task OFF_sans_resultat_et_quota_epuise_Gemini_non_appele_aucun_cache_et_le_resultat_le_signale()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var off = OffFake.Empty();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.True(r.QuotaExhausted);
        Assert.Equal(0, gemini.CallCount);
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
        Assert.Empty(await _t.Db.NutritionFoods.ToListAsync());
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Un_produit_OFF_deja_stocke_ne_sert_jamais_de_rapprochement_flou_pour_un_autre_nom()
    {
        var coach = _t.AddCoach();
        await Build(RizBasmati(), FakeHttpHandler.Returning(QuinoaJson)).CalculateAsync("riz basmati", 100, coach.CoachId);
        var offFoodId = (await _t.Db.NutritionFoods.SingleAsync()).NutritionFoodId;
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        // « riz » ressemble à « riz basmati » à 0,5 (seuil du fuzzy CIQUAL) : le produit de marque doit être exclu
        var r = await Build(OffFake.Empty(), gemini).CalculateAsync("riz", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.NotEqual(offFoodId, r.NutritionFoodId);
        Assert.Equal("Gemini", r.Source);
        Assert.Equal(1, gemini.CallCount);
    }

    // ---------- 3. Pannes : on continue vers Gemini, aucun cache négatif, une seule requête OFF ----------

    public static IEnumerable<object[]> Pannes() => new[]
    {
        new object[] { (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.ServiceUnavailable)) },
        new object[] { (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.TooManyRequests)) },
        new object[] { (Func<FakeHttpHandler>)(() => FakeHttpHandler.Failing(HttpStatusCode.InternalServerError)) },
        new object[] { (Func<FakeHttpHandler>)(() => OffFake.Returning("pas du json")) },
        new object[] { (Func<FakeHttpHandler>)(() => OffFake.Returning("{\"count\":0}")) },
        new object[] { (Func<FakeHttpHandler>)(() => OffFake.Empty()) },
        new object[] { (Func<FakeHttpHandler>)(() => new FakeHttpHandler(_ => throw new HttpRequestException("réseau coupé"))) },
    }.AsEnumerable();

    [Theory]
    [MemberData(nameof(Pannes))]
    public async Task Panne_OFF_la_resolution_continue_vers_Gemini_sans_exception_et_sans_relance(Func<FakeHttpHandler> makeOff)
    {
        var coach = _t.AddCoach();
        var off = makeOff();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var r = await Build(off, gemini).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal("Gemini", r.Source);
        Assert.Equal(1, off.CallCount);     // une seule requête, aucune relance
        Assert.Equal(1, gemini.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
        // le seul cache écrit est le positif issu de Gemini : aucun cache négatif dû à la panne OFF
        Assert.DoesNotContain(await _t.Db.FoodAliasCaches.ToListAsync(), c => c.NutritionFoodId == null);
    }

    [Theory]
    [MemberData(nameof(Pannes))]
    public async Task Panne_OFF_puis_Gemini_en_echec_aucun_cache_negatif_du_tout(Func<FakeHttpHandler> makeOff)
    {
        var coach = _t.AddCoach();
        var off = makeOff();
        var gemini = FakeHttpHandler.Failing();

        var r = await Build(off, gemini).CalculateAsync("quinoa", 100, coach.CoachId);

        Assert.True(r.Failed);
        Assert.False(r.QuotaExhausted);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(1, gemini.CallCount);
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
    }

    [Fact]
    public async Task Timeout_OFF_la_resolution_continue_vers_Gemini_une_seule_requete_OFF()
    {
        // Délai injecté (100 ms) : le test reste rapide.
        var coach = _t.AddCoach();
        var off = new HangingHttpHandler();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await Build(off, gemini, timeout: TimeSpan.FromMilliseconds(100)).CalculateAsync("quinoa", 100, coach.CoachId);
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1));
        Assert.False(r.Failed);
        Assert.Equal("Gemini", r.Source);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(1, gemini.CallCount);
        Assert.DoesNotContain(await _t.Db.FoodAliasCaches.ToListAsync(), c => c.NutritionFoodId == null);
    }

    [Fact]
    public async Task OFF_en_panne_puis_retablie_l_aliment_est_retrouve_chez_OFF_au_calcul_suivant_donc_pas_de_cache_negatif()
    {
        var coach = _t.AddCoach();
        var up = false;
        var off = new FakeHttpHandler(_ => up
            ? OffFake.Ok(OffFake.Json(OffFake.Product("Riz basmati")))
            : FakeHttpHandler.Error(HttpStatusCode.ServiceUnavailable));
        // Gemini : réponse sans macros ni confiance → ne crée rien et la panne OFF ne doit pas rester en mémoire
        var gemini = FakeHttpHandler.Failing();
        var svc = Build(off, gemini);

        var first = await svc.CalculateAsync("riz basmati", 100, coach.CoachId);
        up = true;
        var second = await svc.CalculateAsync("riz basmati", 100, coach.CoachId);

        Assert.True(first.Failed);
        Assert.False(second.Failed);
        Assert.Equal("OpenFoodFacts", second.Source);
        Assert.Equal(2, off.CallCount);
        Assert.Equal(1, gemini.CallCount); // seul le premier passage a payé
    }

    // ---------- 5. Limite de débit ----------

    [Fact]
    public async Task Limiteur_epuise_la_recherche_ne_part_pas_et_la_resolution_continue_vers_Gemini()
    {
        var coach = _t.AddCoach();
        var off = OffFake.Echo();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);
        using var limiter = OffFake.Limiter(1);
        var svc = Build(off, gemini, limiter);

        var r1 = await svc.CalculateAsync("riz basmati", 100, coach.CoachId);   // permis 1 → OFF
        var r2 = await svc.CalculateAsync("quinoa", 100, coach.CoachId);        // limite atteinte → Gemini

        Assert.Equal("OpenFoodFacts", r1.Source);
        Assert.Equal("Gemini", r2.Source);
        Assert.False(r2.Failed);
        Assert.Equal(1, off.CallCount);
        Assert.Equal(1, gemini.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
        Assert.DoesNotContain(await _t.Db.FoodAliasCaches.ToListAsync(), c => c.NutritionFoodId == null);
    }

    // ---------- 6. Dédoublonnage ----------

    [Fact]
    public async Task Trois_ingredients_de_meme_nom_normalise_donnent_une_seule_recherche_OFF()
    {
        var coach = _t.AddCoach();
        var off = RizBasmati();
        var gemini = FakeHttpHandler.Returning(QuinoaJson);

        var results = await Build(off, gemini).CalculateManyAsync(
            new[] { ("Riz basmati", 100m), ("  riz basmati ", 50m), ("RIZ BASMATI", 200m) }, coach.CoachId);

        Assert.All(results, r => Assert.False(r.Failed));
        Assert.Equal(new decimal?[] { 350m, 175m, 700m }, results.Select(r => r.Calories).ToArray());
        Assert.Equal(1, off.CallCount);
        Assert.Equal(0, gemini.CallCount);
        Assert.Equal(1, await _t.Db.NutritionFoods.CountAsync());
        Assert.Equal(1, await _t.Db.FoodAliasCaches.CountAsync());
    }

    [Fact]
    public async Task Ingredients_differents_une_recherche_OFF_chacun()
    {
        var coach = _t.AddCoach();
        var off = OffFake.Echo();

        await Build(off, FakeHttpHandler.Returning(QuinoaJson)).CalculateManyAsync(
            new[] { ("riz basmati", 100m), ("pates completes", 100m), ("riz basmati", 10m) }, coach.CoachId);

        Assert.Equal(2, off.CallCount);
    }

    // ---------- 8. Exposition : MealService ----------

    [Fact]
    public async Task MealService_marque_l_ingredient_OpenFoodFacts_ou_AI_selon_la_source()
    {
        var coach = _t.AddCoach();
        var tab = new MealTab { CoachId = coach.CoachId, Name = "1st" };
        var meal = new Meal { MealTab = tab, Name = "Repas" };
        meal.Ingredients.Add(new MealIngredient { Name = "Riz basmati", QuantityGrams = 100, OrderIndex = 0 });
        meal.Ingredients.Add(new MealIngredient { Name = "Quinoa", QuantityGrams = 100, OrderIndex = 1 });
        _t.Db.Meals.Add(meal);
        await _t.Db.SaveChangesAsync();

        // OFF ne connaît que le riz ; le quinoa passe par Gemini
        var off = new FakeHttpHandler(req =>
        {
            var terms = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query)["search_terms"];
            return OffFake.Ok(terms == "Riz basmati" ? OffFake.Json(OffFake.Product("Riz basmati")) : OffFake.Json());
        });
        var gemini = FakeHttpHandler.Returning(QuinoaJson);
        var nutrition = Build(off, gemini);
        var svc = new MealService(_t.Db, nutrition);

        var resp = await svc.CalculateMacrosAsync(meal.MealId, coach.CoachId);

        Assert.NotNull(resp);
        var byName = resp!.Ingredients.ToDictionary(i => i.Name);
        Assert.Equal("OpenFoodFacts", byName["Riz basmati"].MacroSource);
        Assert.Equal(350m, byName["Riz basmati"].Calories);
        Assert.Equal("AI", byName["Quinoa"].MacroSource);
        Assert.False(resp.AiQuotaExhausted);
        Assert.Equal(1, gemini.CallCount);
        Assert.Equal(1, await _t.Db.AiUsageLogs.CountAsync());
    }
}
