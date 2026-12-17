namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Réglage « sans réflexion » d'une requête Gemini, selon la génération du modèle (règle coût : les tokens
/// de réflexion sont facturés comme de la sortie).
/// - Gemini 2.x : thinkingBudget = 0.
/// - Gemini 3.x et suivants : thinkingBudget = 0 est refusé (400 « invalid argument ») ; on demande
///   thinkingLevel = "minimal".
/// </summary>
public static class GeminiThinking
{
    public static object MinimalConfigFor(string model) =>
        model.StartsWith("gemini-2", StringComparison.OrdinalIgnoreCase)
            ? new { thinkingBudget = 0 }
            : new { thinkingLevel = "minimal" };
}
