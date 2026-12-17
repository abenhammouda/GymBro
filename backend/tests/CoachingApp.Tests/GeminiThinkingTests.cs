using System.Text.Json;
using CoachingApp.Infrastructure.Services;

namespace CoachingApp.Tests;

/// <summary>Gemini 3.x refuse thinkingBudget = 0 (400) : réglage « sans réflexion » selon la génération du modèle.</summary>
public class GeminiThinkingTests
{
    [Theory]
    [InlineData("gemini-2.5-flash", "{\"thinkingBudget\":0}")]
    [InlineData("gemini-2.5-flash-lite", "{\"thinkingBudget\":0}")]
    [InlineData("gemini-3.5-flash-lite", "{\"thinkingLevel\":\"minimal\"}")]
    [InlineData("gemini-3.8-flash", "{\"thinkingLevel\":\"minimal\"}")]
    public void Reglage_sans_reflexion_selon_le_modele(string model, string expectedJson)
        => Assert.Equal(expectedJson, JsonSerializer.Serialize(GeminiThinking.MinimalConfigFor(model)));
}
