using System.Globalization;
using System.Text;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Hybrid macro resolver:
///   1. Normalize raw name (lowercase + strip accents + trim).
///   2. Hit FoodAliasCache (positive or negative cache).
///   3. Miss → fuzzy match against NutritionFood (CIQUAL), free.
///   4. Miss → Open Food Facts (free, globally rate-limited, never consumes AI quota); a reliable
///      result is stored as NutritionFood (Source="OpenFoodFacts") and cached. No answer → next step,
///      never a negative cache.
///   5. Miss → AI quota + Gemini (canonical name → CIQUAL match, else Gemini macros). Cached
///      (positive always, negative only for unrecognized inputs).
///   6. Compute macros = (per 100g) * (qtyGrams / 100).
/// </summary>
public class NutritionCalculatorService
{
    private readonly CoachingDbContext _db;
    private readonly GeminiFoodNormalizerService _normalizer;
    private readonly AiQuotaService _quota;
    private readonly OpenFoodFactsService? _openFoodFacts;
    private readonly ILogger<NutritionCalculatorService> _logger;
    private const double MinConfidence = 0.5;

    /// <summary>
    /// Score minimal pour rapprocher les noms canoniques renvoyés par l'IA d'un aliment CIQUAL (même seuil que le
    /// rapprochement direct). En dessous, on garde les macros estimées par Gemini plutôt qu'un aliment sans rapport.
    /// </summary>
    internal const double AiMatchThreshold = 0.5;

    // Mots sans valeur pour comparer deux noms d'aliments : sans ce filtre, « tajine de kefta » et
    // « huile de tournesol » partageaient « de » et étaient rapprochés.
    private static readonly HashSet<string> MatchStopWords = new()
    {
        "de", "du", "des", "la", "le", "les", "au", "aux", "en", "et", "a", "un", "une",
        "the", "of", "and", "with", "in", "on"
    };

    public NutritionCalculatorService(
        CoachingDbContext db,
        GeminiFoodNormalizerService normalizer,
        AiQuotaService quota,
        ILogger<NutritionCalculatorService> logger,
        OpenFoodFactsService? openFoodFacts = null)
    {
        _quota = quota;
        _openFoodFacts = openFoodFacts;
        _db = db;
        _normalizer = normalizer;
        _logger = logger;
    }

    public record NutritionResult(
        bool Failed,
        int? NutritionFoodId,
        decimal? Calories,
        decimal? Proteins,
        decimal? Carbs,
        decimal? Fats,
        bool QuotaExhausted = false,
        string? Source = null
    );

    private static readonly NutritionResult FailedResult = new(true, null, null, null, null, null);
    private static readonly NutritionResult QuotaResult = new(true, null, null, null, null, null, QuotaExhausted: true);

    /// <summary>
    /// Single ingredient. Free paths (cache, CIQUAL) first; Gemini is called only on a miss and
    /// only if the coach still has AI quota (otherwise QuotaExhausted = true, nothing is cached).
    /// </summary>
    public async Task<NutritionResult> CalculateAsync(string rawName, decimal quantityGrams, int coachId, CancellationToken ct = default)
    {
        var results = await CalculateManyAsync(new[] { (rawName, quantityGrams) }, coachId, ct);
        return results[0];
    }

    /// <summary>
    /// Several ingredients of one request. Ingredients sharing the same normalized name are
    /// resolved once (one possible Gemini call, one FoodAliasCache row), then scaled by quantity.
    /// Results are returned in input order.
    /// </summary>
    public async Task<List<NutritionResult>> CalculateManyAsync(
        IReadOnlyList<(string RawName, decimal QuantityGrams)> items, int coachId, CancellationToken ct = default)
    {
        var resolved = new Dictionary<string, (NutritionFood? Food, bool QuotaExhausted)>();
        var results = new List<NutritionResult>(items.Count);

        foreach (var (rawName, quantityGrams) in items)
        {
            if (string.IsNullOrWhiteSpace(rawName) || quantityGrams <= 0)
            {
                results.Add(FailedResult);
                continue;
            }

            var key = Normalize(rawName);
            if (!resolved.TryGetValue(key, out var r))
            {
                r = await ResolveFoodAsync(rawName, key, coachId, ct);
                resolved[key] = r;
            }

            if (r.QuotaExhausted) { results.Add(QuotaResult); continue; }
            if (r.Food == null) { results.Add(FailedResult); continue; }

            var food = r.Food;
            var factor = quantityGrams / 100m;
            results.Add(new NutritionResult(
                Failed: false,
                NutritionFoodId: food.NutritionFoodId,
                Calories: Math.Round(food.CaloriesPer100g * factor, 2),
                Proteins: Math.Round(food.ProteinsPer100g * factor, 2),
                Carbs: Math.Round(food.CarbsPer100g * factor, 2),
                Fats: Math.Round(food.FatsPer100g * factor, 2),
                Source: food.Source));
        }

        return results;
    }

    /// <summary>Nombre maximal de noms vérifiés par appel de <see cref="FindUnknownAsync"/>.</summary>
    public const int MaxNamesToCheck = 100;

    /// <summary>
    /// Vérification gratuite, sans écriture ni appel externe : renvoie, dédoublonnés et dans l'ordre, les noms
    /// qui ne sont ni dans FoodAliasCache (positif ou négatif) ni rapprochables de CIQUAL, c'est-à-dire ceux
    /// dont le calcul pourrait demander Gemini. Open Food Facts n'est pas interrogé ici (limite globale de
    /// recherches par minute) : un produit qu'il connaît figure donc dans la liste.
    /// Mêmes règles que <see cref="ResolveFoodAsync"/> pour le cache et CIQUAL.
    /// </summary>
    public async Task<List<string>> FindUnknownAsync(IEnumerable<string> rawNames, CancellationToken ct = default)
    {
        var byKey = new Dictionary<string, string>();
        foreach (var raw in rawNames)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var key = Normalize(raw);
            if (!byKey.ContainsKey(key)) byKey[key] = raw.Trim();
            if (byKey.Count >= MaxNamesToCheck) break;
        }
        if (byKey.Count == 0) return new List<string>();

        var keys = byKey.Keys.ToList();
        var cachedKeys = await _db.FoodAliasCaches
            .Where(c => keys.Contains(c.NormalizedInput))
            .Select(c => c.NormalizedInput)
            .ToListAsync(ct);
        var cached = cachedKeys.ToHashSet();

        var remaining = keys.Where(k => !cached.Contains(k)).ToList();
        if (remaining.Count == 0) return new List<string>();

        var allFoods = await _db.NutritionFoods
            .Where(f => f.Source != OpenFoodFactsService.SourceName)
            .ToListAsync(ct);

        return remaining
            .Where(k => TryDirectFuzzyMatch(k, allFoods) == null)
            .Select(k => byKey[k])
            .ToList();
    }

    private async Task<(NutritionFood? Food, bool QuotaExhausted)> ResolveFoodAsync(
        string rawName, string key, int coachId, CancellationToken ct)
    {
        // 1. Cache lookup (free)
        var cached = await _db.FoodAliasCaches
            .Include(c => c.NutritionFood)
            .FirstOrDefaultAsync(c => c.NormalizedInput == key, ct);

        if (cached != null)
        {
            // Negative cache (NutritionFood == null) — we tried before, no match
            return (cached.NutritionFood, false);
        }

        // 2. Load all foods once — reused for direct match and AI-guided match
        // Les produits Open Food Facts (marques) ne servent qu'à leur propre entrée de cache : jamais de
        // rapprochement flou d'un autre nom vers un produit de marque.
        var allFoods = await _db.NutritionFoods
            .Where(f => f.Source != OpenFoodFactsService.SourceName)
            .ToListAsync(ct);

        // 3. Direct fuzzy match against DB (free, no API call)
        var food = TryDirectFuzzyMatch(key, allFoods);
        if (food != null)
        {
            _logger.LogDebug("Direct match for '{Key}' → '{Food}' (no AI call)", key, food.CanonicalName);
        }

        // 3 bis. Open Food Facts (gratuit, 6 recherches/min au plus pour toute l'application — OpenFoodFactsService.MaxSearchesPerMinute —, aucun quota IA).
        // Aucune réponse (panne, limite, pas de produit fiable) : on continue vers Gemini, sans cache négatif.
        if (food == null && _openFoodFacts != null)
        {
            var off = await _openFoodFacts.FindAsync(rawName, ct);
            if (off != null)
            {
                _logger.LogInformation("Open Food Facts match for '{Raw}' -> '{Name}' (no AI call)", rawName, off.Name);
                var offFood = new NutritionFood
                {
                    CanonicalName   = off.Name,
                    CanonicalNameFr = off.NameFr,
                    CaloriesPer100g = off.KcalPer100g,
                    ProteinsPer100g = off.ProteinsPer100g,
                    CarbsPer100g    = off.CarbsPer100g,
                    FatsPer100g     = off.FatsPer100g,
                    Source          = OpenFoodFactsService.SourceName
                };
                _db.NutritionFoods.Add(offFood);
                await _db.SaveChangesAsync(ct);
                await TryCacheAsync(key, offFood, ct);
                return (offFood, false);
            }
        }

        bool isNegative = false;
        if (food == null)
        {
            // 4. AI call (paid) → canonical name match → Gemini macros fallback
            if (!_normalizer.IsConfigured)
            {
                // No key: no call, no quota, no negative cache (the food may be valid).
                _logger.LogWarning("GeminiApi:ApiKey not configured, skipping Gemini for '{Raw}'", rawName);
                return (null, false);
            }
            var usage = await _quota.ConsumeAsync(coachId, AiFeature.FoodMacros, _normalizer.Model);
            if (usage == null)
            {
                _logger.LogInformation("AI quota exhausted for coach {CoachId}, skipping Gemini for '{Raw}'", coachId, rawName);
                // Not a negative cache: the food may be perfectly valid, we just can't ask.
                return (null, true);
            }
            (food, isNegative) = await ResolveViaAiAsync(rawName, allFoods, usage, ct);
        }

        // 5. Cache: positive always; negative only for truly unrecognized inputs
        if (food != null || isNegative)
            await TryCacheAsync(key, food, ct);
        return (food, false);
    }

    /// <summary>
    /// Writes the alias cache row immediately, tolerating a concurrent request that cached the same
    /// key first (unique index on NormalizedInput): our row is detached and abandoned, the computed
    /// result is kept and the existing row is used. Never fails the request for this reason.
    /// </summary>
    private async Task TryCacheAsync(string key, NutritionFood? food, CancellationToken ct)
    {
        var entry = _db.FoodAliasCaches.Add(new FoodAliasCache
        {
            NormalizedInput = key,
            NutritionFoodId = food?.NutritionFoodId,
            CreatedAt = DateTime.UtcNow
        });
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Detach so later SaveChanges calls (meal save, quota) don't re-fail on this row.
            entry.State = EntityState.Detached;
            if (await _db.FoodAliasCaches.AsNoTracking().AnyAsync(c => c.NormalizedInput == key, ct))
                _logger.LogInformation("FoodAliasCache for '{Key}' already written by a concurrent request, using it", key);
            else
                throw new InvalidOperationException("FoodAliasCache write failed", ex);
        }
    }

    private static NutritionFood? TryDirectFuzzyMatch(string normalizedKey, IList<NutritionFood> allFoods, double threshold = 0.5)
    {
        var candidates = new[] { normalizedKey };
        var best = allFoods
            .Select(nf => new
            {
                Food = nf,
                Score = Math.Max(
                    BestScore(Normalize(nf.CanonicalName), candidates),
                    nf.CanonicalNameFr == null ? 0 : BestScore(Normalize(nf.CanonicalNameFr), candidates))
            })
            .Where(x => x.Score >= threshold)
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();
        return best?.Food;
    }

    // Returns (food, isNegative).
    // isNegative=true means the input is not a real food → caller stores a negative cache.
    // isNegative=false with food==null means we have no data but shouldn't cache negatively.
    private async Task<(NutritionFood? food, bool isNegative)> ResolveViaAiAsync(
        string rawName, IList<NutritionFood> allFoods, AiUsageLog usage, CancellationToken ct)
    {
        var ai = await _normalizer.NormalizeFoodAsync(rawName, ct);
        if (ai == null)
        {
            // Call failed (429 after retries, network, parse error...): the call is still counted,
            // but we must NOT cache a negative — the food may be valid and the failure transient.
            await _quota.MarkFailedAsync(usage);
            return (null, false);
        }
        if (ai.Confidence < MinConfidence) return (null, true);

        // Build candidate keywords (normalized) from both canonical names
        var candidates = new[] { ai.CanonicalFr, ai.CanonicalEn }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(Normalize)
            .Distinct()
            .ToList();

        if (candidates.Count == 0) return (null, true);

        // Fuzzy match against loaded foods (no extra DB query)
        var best = allFoods
            .Select(nf => new
            {
                Food = nf,
                Score = Math.Max(
                    BestScore(Normalize(nf.CanonicalName), candidates),
                    nf.CanonicalNameFr == null ? 0 : BestScore(Normalize(nf.CanonicalNameFr), candidates))
            })
            .Where(x => x.Score >= AiMatchThreshold)
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        if (best != null)
            return (best.Food, false);

        // No CIQUAL match — fall back to Gemini-provided macro estimates
        if (ai.KcalPer100g != null)
        {
            _logger.LogInformation("No CIQUAL match for '{Raw}' — using Gemini macros (en='{En}' fr='{Fr}' kcal={Kcal})",
                rawName, ai.CanonicalEn, ai.CanonicalFr, ai.KcalPer100g);

            var aiFood = new NutritionFood
            {
                CanonicalName    = string.IsNullOrWhiteSpace(ai.CanonicalEn) ? rawName : ai.CanonicalEn,
                CanonicalNameFr  = string.IsNullOrWhiteSpace(ai.CanonicalFr) ? null : ai.CanonicalFr,
                CaloriesPer100g  = ai.KcalPer100g.Value,
                ProteinsPer100g  = ai.ProteinPer100g ?? 0,
                CarbsPer100g     = ai.CarbsPer100g ?? 0,
                FatsPer100g      = ai.FatPer100g ?? 0,
                Source           = "Gemini"
            };
            _db.NutritionFoods.Add(aiFood);
            await _db.SaveChangesAsync(ct);
            return (aiFood, false);
        }

        _logger.LogInformation("No CIQUAL match and no AI macros for '{Raw}' (en='{En}' fr='{Fr}' conf={Conf})",
            rawName, ai.CanonicalEn, ai.CanonicalFr, ai.Confidence);
        return (null, true);
    }

    /// <summary>
    /// Simple token-overlap score (Jaccard-ish). Returns a value in [0, 1].
    /// </summary>
    internal static double BestScore(string foodName, IEnumerable<string> candidates)
    {
        var foodTokens = Tokens(foodName);
        if (foodTokens.Count == 0) return 0;

        double best = 0;
        foreach (var cand in candidates)
        {
            var candTokens = Tokens(cand);
            if (candTokens.Count == 0) continue;

            var inter = foodTokens.Intersect(candTokens).Count();
            var union = foodTokens.Union(candTokens).Count();
            double score = (double)inter / union;

            // Exact-match bonus
            if (foodName == cand) score = 1.0;

            if (score > best) best = score;
        }
        return best;
    }

    private static HashSet<string> Tokens(string s) =>
        s.Split(new[] { ' ', ',', '-', '\'', '’', '/' }, StringSplitOptions.RemoveEmptyEntries)
         .Where(t => t.Length > 1 && !MatchStopWords.Contains(t))
         .ToHashSet();

    public static string Normalize(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var lower = input.Trim().ToLowerInvariant();
        var normalized = lower.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
