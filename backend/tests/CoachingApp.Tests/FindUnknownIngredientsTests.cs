using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>
/// Vérification gratuite avant le calcul IA des macros : seuls les ingrédients ni en cache ni dans CIQUAL
/// sont « inconnus ». Aucun appel Gemini, aucun quota, rien d'écrit.
/// </summary>
public class FindUnknownIngredientsTests : IDisposable
{
    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    private (NutritionCalculatorService Svc, FakeHttpHandler Handler) Build()
    {
        var handler = FakeHttpHandler.Returning("{}");
        var svc = new NutritionCalculatorService(
            _t.Db, TestDb.Normalizer(handler), _t.Quota(), NullLogger<NutritionCalculatorService>.Instance);
        return (svc, handler);
    }

    [Fact]
    public async Task Aliments_en_cache_ou_dans_CIQUAL_ne_sont_pas_inconnus()
    {
        var food = _t.AddFood("chicken breast cooked", "blanc de poulet cuit");
        _t.AddFood("white rice cooked", "riz blanc cuit");
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "poulet grille", NutritionFoodId = food.NutritionFoodId, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var (svc, handler) = Build();

        var unknown = await svc.FindUnknownAsync(new[] { "Poulet grillé", "riz blanc cuit" });

        Assert.Empty(unknown);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Cache_negatif_n_est_pas_inconnu_car_il_ne_coutera_rien()
    {
        _t.Db.FoodAliasCaches.Add(new() { NormalizedInput = "azerty", NutritionFoodId = null, CreatedAt = DateTime.UtcNow });
        await _t.Db.SaveChangesAsync();
        var (svc, _) = Build();

        Assert.Empty(await svc.FindUnknownAsync(new[] { "Azerty" }));
    }

    [Fact]
    public async Task Renvoie_les_inconnus_dedoublonnes_dans_l_ordre_avec_le_nom_saisi()
    {
        _t.AddFood("white rice cooked", "riz blanc cuit");
        var (svc, _) = Build();

        var unknown = await svc.FindUnknownAsync(new[] { " Pâtes carbonara ", "riz blanc cuit", "pates CARBONARA", "Tajine d'agneau", "", "  " });

        Assert.Equal(new[] { "Pâtes carbonara", "Tajine d'agneau" }, unknown);
    }

    [Fact]
    public async Task Un_produit_Open_Food_Facts_ne_sert_pas_de_correspondance_pour_un_autre_nom()
    {
        var off = _t.AddFood("Nutella", "Nutella");
        off.Source = OpenFoodFactsService.SourceName;
        await _t.Db.SaveChangesAsync();
        var (svc, _) = Build();

        Assert.Equal(new[] { "nutella" }, await svc.FindUnknownAsync(new[] { "nutella" }));
    }

    [Fact]
    public async Task N_ecrit_rien_et_ne_consomme_pas_de_quota()
    {
        var coach = _t.AddCoach();
        var (svc, handler) = Build();

        await svc.FindUnknownAsync(new[] { "plat inconnu", "autre plat" });

        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
        Assert.Empty(await _t.Db.FoodAliasCaches.ToListAsync());
    }

    [Fact]
    public async Task Ne_verifie_pas_plus_de_MaxNamesToCheck_noms()
    {
        var (svc, _) = Build();
        var names = Enumerable.Range(0, NutritionCalculatorService.MaxNamesToCheck + 20).Select(i => $"plat {i}");

        var unknown = await svc.FindUnknownAsync(names);

        Assert.Equal(NutritionCalculatorService.MaxNamesToCheck, unknown.Count);
    }
}
