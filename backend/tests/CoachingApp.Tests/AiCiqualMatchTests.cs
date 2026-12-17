using CoachingApp.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>
/// Rapprochement des noms canoniques de l'IA avec CIQUAL : un mot vide commun (« de ») ne suffit plus ;
/// sous le seuil, on garde les macros estimées par Gemini (bug constaté : « tajine de kefta » → huile de tournesol).
/// </summary>
public class AiCiqualMatchTests : IDisposable
{
    private const string KeftaJson =
        "{\"canonical_en\":\"baked kefta tagine\",\"canonical_fr\":\"tajine de kefta au four\",\"confidence\":0.9," +
        "\"kcal_per_100g\":160,\"protein_per_100g\":12,\"carbs_per_100g\":6,\"fat_per_100g\":10}";

    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task Un_mot_vide_commun_ne_suffit_pas_pour_le_rapprochement_direct()
    {
        _t.AddFood("sunflower oil", "huile de tournesol");
        var handler = FakeHttpHandler.Returning("{}");
        var svc = new NutritionCalculatorService(_t.Db, TestDb.Normalizer(handler), _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

        // « de » est le seul mot commun avec « huile de tournesol » : l'aliment reste inconnu.
        Assert.Equal(new[] { "tajine de kefta" }, (await svc.FindUnknownAsync(new[] { "tajine de kefta" })).ToArray());
    }

    [Fact]
    public async Task Sans_aliment_CIQUAL_proche_on_garde_les_macros_Gemini()
    {
        var coach = _t.AddCoach();
        _t.AddFood("sunflower oil", "huile de tournesol", kcal: 884, p: 0, c: 0, f: 100);
        var handler = FakeHttpHandler.Returning(KeftaJson);
        var svc = new NutritionCalculatorService(_t.Db, TestDb.Normalizer(handler), _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

        var r = await svc.CalculateAsync("tajine de kefta maison au four", 250, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal("Gemini", r.Source);
        Assert.Equal(400m, r.Calories);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Un_aliment_CIQUAL_vraiment_proche_reste_choisi()
    {
        var coach = _t.AddCoach();
        _t.AddFood("sunflower oil", "huile de tournesol", kcal: 884, p: 0, c: 0, f: 100);
        var kefta = _t.AddFood("kefta tagine", "tajine de kefta", kcal: 150, p: 11, c: 5, f: 9);
        var handler = FakeHttpHandler.Returning(KeftaJson);
        var svc = new NutritionCalculatorService(_t.Db, TestDb.Normalizer(handler), _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);

        var r = await svc.CalculateAsync("tajine kefta du chef", 100, coach.CoachId);

        Assert.False(r.Failed);
        Assert.Equal(kefta.NutritionFoodId, r.NutritionFoodId);
    }
}
