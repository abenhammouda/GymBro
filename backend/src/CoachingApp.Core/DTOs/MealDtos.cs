namespace CoachingApp.Core.DTOs;

public record MealIngredientDto(
    int? MealIngredientId,
    string Name,
    decimal QuantityGrams,
    int OrderIndex,
    decimal? Calories,
    decimal? Proteins,
    decimal? Carbs,
    decimal? Fats,
    string? MacroSource,
    bool MacroCalculationFailed
);

public record MealResponse(
    int MealId,
    int MealTabId,
    string Name,
    string? Description,
    string? ImageUrl,
    int OrderIndex,
    List<MealIngredientDto> Ingredients,
    decimal? TotalCalories,
    decimal? TotalProteins,
    decimal? TotalCarbs,
    decimal? TotalFats,
    bool HasFailedIngredients,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool AiQuotaExhausted = false
);

public record CreateMealRequest(
    int MealTabId,
    string Name,
    string? Description,
    List<MealIngredientDto> Ingredients,
    int OrderIndex,
    bool CalculateMacrosWithAI = false
);

public record UpdateMealRequest(
    string Name,
    string? Description,
    List<MealIngredientDto> Ingredients
);

/// <summary>Noms d'ingrédients à vérifier avant de proposer le calcul IA.</summary>
public record CheckIngredientsRequest(List<string> Names);

/// <summary>Ingrédients ni en cache ni dans CIQUAL : leur calcul pourrait demander l'IA (ou Open Food Facts).</summary>
public record CheckIngredientsResponse(List<string> Unknown);

public record ManualMacrosDto(
    decimal Calories,
    decimal Proteins,
    decimal Carbs,
    decimal Fats
);
