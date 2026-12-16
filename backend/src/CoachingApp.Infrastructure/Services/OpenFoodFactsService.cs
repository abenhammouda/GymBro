using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Recherche les macros d'un aliment dans Open Food Facts (gratuit, sans clé, licence ODbL).
///
/// Contraintes de l'API (documentation officielle) :
///  - 10 recherches par minute et par adresse IP, bannissement possible au-delà : un limiteur GLOBAL
///    (partagé par toute l'application, pas par coach) plafonne à 6 par minute ; limite atteinte → pas de
///    réponse immédiate, sans attente ni file.
///  - User-Agent personnalisé exigé (« NomApp/Version (contact) ») : lu dans OpenFoodFacts:UserAgent.
///  - Le serveur peut répondre 503 quand il est chargé : aucune relance, on passe à l'étape suivante.
///
/// Renvoie null (« pas de réponse ») pour toute situation sans résultat fiable : limite atteinte, timeout,
/// 429/503, erreur réseau, JSON inattendu, aucun produit dont le nom a exactement les mêmes mots informatifs et dont les macros sont
/// cohérentes. Ne lève jamais (hors annulation demandée par l'appelant).
/// </summary>
public class OpenFoodFactsService
{
    /// <summary>Valeur de NutritionFood.Source pour un aliment issu d'Open Food Facts.</summary>
    public const string SourceName = "OpenFoodFacts";

    // Le compteur est en mémoire (une seule instance du serveur supposée) et repart de zéro à chaque
    // redémarrage : 6 par minute garde de la marge sous la limite réelle de 10.
    public const int MaxSearchesPerMinute = 6;
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(4);

    private const int MaxQueryLength = 100;

    // Liste volontairement courte : « sans » n'y figure pas (il change le sens d'un aliment).
    private static readonly HashSet<string> StopWords = new()
    {
        "de", "du", "des", "d", "la", "le", "les", "l", "au", "aux", "a", "en", "et", "the", "of", "and", "with"
    };

    private const string DefaultBaseUrl = "https://world.openfoodfacts.org";
    // Format exigé par Open Food Facts : « NomApp/Version (contact) ». Surchargeable par OpenFoodFacts:UserAgent.
    private const string DefaultUserAgent = "CoachFlow/1.0 (+http://coachflow.runasp.net)";
    private const int PageSize = 10;

    // Limite par IP du serveur → limiteur partagé par toutes les instances du service (le service est scoped).
    private static readonly Lazy<RateLimiter> SharedLimiter = new(() => CreateLimiter());

    private readonly HttpClient _httpClient;
    private readonly ILogger<OpenFoodFactsService> _logger;
    private readonly string _baseUrl;
    private readonly string _userAgent;
    private readonly RateLimiter _limiter;
    private readonly TimeSpan _requestTimeout;

    /// <param name="limiter">Surcharge pour les tests ; en production, le limiteur global partagé.</param>
    /// <param name="requestTimeout">Surcharge pour les tests ; défaut 4 s.</param>
    public OpenFoodFactsService(
        IHttpClientFactory factory, IConfiguration config, ILogger<OpenFoodFactsService> logger,
        RateLimiter? limiter = null, TimeSpan? requestTimeout = null)
    {
        _requestTimeout = requestTimeout ?? RequestTimeout;
        _httpClient = factory.CreateClient();
        _logger = logger;
        _baseUrl = (config["OpenFoodFacts:BaseUrl"] ?? DefaultBaseUrl).TrimEnd('/');
        var ua = config["OpenFoodFacts:UserAgent"];
        _userAgent = string.IsNullOrWhiteSpace(ua) ? DefaultUserAgent : ua;
        _limiter = limiter ?? SharedLimiter.Value;
    }

    public static RateLimiter CreateLimiter(int permitsPerMinute = MaxSearchesPerMinute) =>
        new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = permitsPerMinute,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 12,
            QueueLimit = 0,
            AutoReplenishment = true
        });

    /// <summary>Recherches encore permises dans la minute glissante, pour toute l'application.</summary>
    public long? RemainingSearchesThisMinute => _limiter.GetStatistics()?.CurrentAvailablePermits;

    public record OffFood(
        string Name, string? NameFr, decimal KcalPer100g, decimal ProteinsPer100g, decimal CarbsPer100g, decimal FatsPer100g);

    /// <summary>Une recherche au plus. null = pas de réponse exploitable.</summary>
    public async Task<OffFood?> FindAsync(string rawName, CancellationToken ct = default)
    {
        var query = rawName?.Trim();
        if (string.IsNullOrEmpty(query)) return null;

        // Garde avant tout permis et tout appel réseau : nom trop long ou sans mot exploitable.
        var normalizedQuery = NutritionCalculatorService.Normalize(query);
        if (normalizedQuery.Length > MaxQueryLength || InformativeWords(normalizedQuery).Count == 0 ||
            !System.Text.RegularExpressions.Regex.IsMatch(normalizedQuery, @"\p{L}{2,}"))
        {
            _logger.LogInformation("Open Food Facts: nom ignoré (trop long ou sans mot exploitable) : '{Raw}'", rawName);
            return null;
        }

        using (var lease = _limiter.AttemptAcquire(1))
        {
            if (!lease.IsAcquired)
            {
                _logger.LogWarning("Open Food Facts: limite de {Max} recherches/minute atteinte, '{Raw}' non recherché", MaxSearchesPerMinute, rawName);
                return null;
            }
        }

        var url = $"{_baseUrl}/cgi/search.pl?search_terms={Uri.EscapeDataString(query)}" +
                  $"&search_simple=1&action=process&json=1&page_size={PageSize}" +
                  "&fields=product_name,product_name_fr,nutriments,countries_tags,completeness" +
                  "&tagtype_0=countries&tag_contains_0=contains&tag_0=france";

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_requestTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");

            using var response = await _httpClient.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Open Food Facts: HTTP {Status} pour '{Raw}'", (int)response.StatusCode, rawName);
                return null;
            }

            var body = await response.Content.ReadAsStringAsync(cts.Token);
            return PickBest(query, body);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // annulation voulue par l'appelant (requête abandonnée), pas une panne d'Open Food Facts
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Open Food Facts: timeout ({Sec}s) pour '{Raw}'", _requestTimeout.TotalSeconds, rawName);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException)
        {
            _logger.LogWarning(ex, "Open Food Facts: échec pour '{Raw}'", rawName);
            return null;
        }
    }

    /// <summary>
    /// Parmi les produits renvoyés, garde ceux dont l'ensemble des mots informatifs du nom est ÉGAL à celui du nom
    /// cherché (un mot en plus ou en moins = autre produit) et dont les macros sont présentes et plausibles ;
    /// entre candidats égaux, le plus complet. En cas de doute, null.
    /// </summary>
    internal OffFood? PickBest(string query, string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("products", out var products) ||
            products.ValueKind != JsonValueKind.Array)
        {
            _logger.LogWarning("Open Food Facts: réponse inattendue pour '{Raw}'", query);
            return null;
        }

        var queryWords = InformativeWords(NutritionCalculatorService.Normalize(query));
        OffFood? best = null;
        double bestCompleteness = -1;

        foreach (var p in products.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object) continue;

            var nameFr = ReadString(p, "product_name_fr");
            var name = ReadString(p, "product_name");
            var displayName = nameFr ?? name;
            if (displayName == null) continue;

            var sameName = false;
            foreach (var n in new[] { nameFr, name })
                if (n != null && InformativeWords(NutritionCalculatorService.Normalize(n)).SetEquals(queryWords))
                    sameName = true;
            if (!sameName) continue;

            if (!p.TryGetProperty("nutriments", out var nut) || nut.ValueKind != JsonValueKind.Object) continue;
            var kcal = ReadNumber(nut, "energy-kcal_100g");
            var prot = ReadNumber(nut, "proteins_100g");
            var carb = ReadNumber(nut, "carbohydrates_100g");
            var fat = ReadNumber(nut, "fat_100g");
            if (!IsPlausible(kcal, prot, carb, fat)) continue;

            var completeness = ReadNumber(p, "completeness") ?? 0m;
            if ((double)completeness > bestCompleteness)
            {
                bestCompleteness = (double)completeness;
                best = new OffFood(
                    Truncate(displayName), nameFr == null ? null : Truncate(nameFr),
                    Math.Round(kcal!.Value, 2), Math.Round(prot!.Value, 2),
                    Math.Round(carb!.Value, 2), Math.Round(fat!.Value, 2));
            }
        }

        if (best == null)
            _logger.LogInformation("Open Food Facts: aucun produit fiable pour '{Raw}'", query);
        return best;
    }

    /// <summary>Les quatre valeurs présentes, ≥ 0, macros ≤ 100 g, kcal ≤ 900 et P+G+L ≤ 100, et |kcal − (4P+4G+9L)| ≤ max(25 % kcal, 10 kcal).</summary>
    internal static bool IsPlausible(decimal? kcal, decimal? prot, decimal? carb, decimal? fat)
    {
        if (kcal == null || prot == null || carb == null || fat == null) return false;
        if (kcal < 0 || prot < 0 || carb < 0 || fat < 0) return false;
        if (prot > 100 || carb > 100 || fat > 100 || kcal > 900) return false;
        if (prot + carb + fat > 100) return false;
        var expected = 4 * prot.Value + 4 * carb.Value + 9 * fat.Value;
        if (Math.Abs(kcal.Value - expected) > Math.Max(0.25m * kcal.Value, 10m)) return false;
        return true;
    }

    /// <summary>Mots informatifs d'un nom déjà normalisé (casse, accents) : lettres/chiffres, sans mots vides.</summary>
    internal static HashSet<string> InformativeWords(string normalized) =>
        System.Text.RegularExpressions.Regex.Split(normalized, @"[^\p{L}\p{N}]+")
            .Where(w => w.Length > 0 && !StopWords.Contains(w))
            .ToHashSet();

    private static string? ReadString(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var v) || v.ValueKind != JsonValueKind.String) return null;
        var s = v.GetString()?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    // OFF renvoie normalement des nombres, parfois des chaînes : on accepte les deux, sinon « absent ».
    private static decimal? ReadNumber(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.TryGetDecimal(out var d) ? d : null;
        if (v.ValueKind == JsonValueKind.String &&
            decimal.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ds)) return ds;
        return null;
    }

    private static string Truncate(string s) => s.Length <= 200 ? s : s[..200];
}
