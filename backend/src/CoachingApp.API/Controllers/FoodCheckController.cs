using System.Diagnostics;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoachingApp.API.Controllers;

/// <summary>
/// Vérification manuelle de la résolution des aliments. Disponible uniquement en environnement
/// Development (404 ailleurs) : pas d'authentification, pour pouvoir tester depuis le navigateur.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/food-check")]
public class FoodCheckController : ControllerBase
{
    private readonly OpenFoodFactsService _openFoodFacts;
    private readonly NutritionCalculatorService _calculator;
    private readonly AiQuotaService _quota;
    private readonly IWebHostEnvironment _env;

    public FoodCheckController(
        OpenFoodFactsService openFoodFacts,
        NutritionCalculatorService calculator,
        AiQuotaService quota,
        IWebHostEnvironment env)
    {
        _openFoodFacts = openFoodFacts;
        _calculator = calculator;
        _quota = quota;
        _env = env;
    }

    /// <summary>
    /// Open Food Facts seul : gratuit, aucun appel Gemini, aucun quota IA consommé, rien écrit en base.
    /// Chaque appel consomme une des 6 recherches par minute de l'application.
    /// </summary>
    [HttpGet("off")]
    public async Task<IActionResult> OpenFoodFactsOnly([FromQuery] string name, CancellationToken ct)
    {
        if (!_env.IsDevelopment()) return NotFound();

        var before = _openFoodFacts.RemainingSearchesThisMinute;
        var timer = Stopwatch.StartNew();
        var food = await _openFoodFacts.FindAsync(name, ct);
        timer.Stop();
        var after = _openFoodFacts.RemainingSearchesThisMinute;

        return Ok(new
        {
            recherche = name,
            trouve = food != null,
            produit = food,
            dureeMs = timer.ElapsedMilliseconds,
            // Consommation de l'API Open Food Facts : recherches restantes dans la minute glissante.
            openFoodFacts = new
            {
                limiteParMinute = OpenFoodFactsService.MaxSearchesPerMinute,
                restantesAvant = before,
                restantesApres = after,
                rechercheEnvoyee = before != after
            }
        });
    }

    /// <summary>
    /// Chaîne complète pour un coach : cache → CIQUAL → Open Food Facts → quota + Gemini.
    /// ATTENTION : peut appeler Gemini (payant) et consomme alors une unité du quota IA du coach.
    /// Écrit en base comme un vrai calcul (cache d'aliments, journal d'usage IA).
    /// </summary>
    [HttpGet("resolve")]
    public async Task<IActionResult> Resolve(
        [FromQuery] string name, [FromQuery] int coachId, [FromQuery] decimal grams = 100, CancellationToken ct = default)
    {
        if (!_env.IsDevelopment()) return NotFound();

        var quotaBefore = await _quota.GetStatusAsync(coachId);
        var offBefore = _openFoodFacts.RemainingSearchesThisMinute;
        var timer = Stopwatch.StartNew();
        var result = await _calculator.CalculateAsync(name, grams, coachId, ct);
        timer.Stop();
        var quotaAfter = await _quota.GetStatusAsync(coachId);
        var offAfter = _openFoodFacts.RemainingSearchesThisMinute;

        return Ok(new
        {
            recherche = name,
            grammes = grams,
            // "OpenFoodFacts", "Gemini", "CIQUAL"… ; null si rien n'a été trouvé.
            source = result.Source,
            echec = result.Failed,
            quotaIaEpuise = result.QuotaExhausted,
            macros = new { calories = result.Calories, proteines = result.Proteins, glucides = result.Carbs, lipides = result.Fats },
            dureeMs = timer.ElapsedMilliseconds,
            // Consommation Open Food Facts (gratuit, limité à 6 recherches par minute).
            openFoodFacts = new
            {
                limiteParMinute = OpenFoodFactsService.MaxSearchesPerMinute,
                restantesAvant = offBefore,
                restantesApres = offAfter,
                rechercheEnvoyee = offBefore != offAfter
            },
            // Consommation Gemini (payant) : quota IA mensuel du coach, avant et après cet appel.
            quotaIa = new
            {
                limite = quotaAfter.Limit,
                utiliseAvant = quotaBefore.Used,
                utiliseApres = quotaAfter.Used,
                appelGeminiEnvoye = quotaAfter.Used != quotaBefore.Used
            }
        });
    }
}
