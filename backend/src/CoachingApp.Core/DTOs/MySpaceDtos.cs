using System.ComponentModel.DataAnnotations;

namespace CoachingApp.Core.DTOs;

/// <summary>Une semaine de l'adhérent connecté (B-012) : de quoi afficher accueil, programme et repas en un appel.</summary>
public class MyWeekDto
{
    public DateTime Start { get; set; }
    public MyCoachDto? Coach { get; set; }      // null : pas de suivi en cours
    public MyMacrosDto? DailyTarget { get; set; }
    public List<MySessionDto> Sessions { get; set; } = new();
    public List<MyMealDto> Meals { get; set; } = new();
}

public class MyCoachDto
{
    public string Name { get; set; } = string.Empty;
    public string? Specialization { get; set; }
    public string? Picture { get; set; }
    public bool Paused { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? Bio { get; set; }
    /// <summary>Ce que l'adhérent a partagé de ses suivis précédents, null s'il n'en avait pas.</summary>
    public MySharedPastDto? SharedPast { get; set; }
}

public class MySharedPastDto
{
    public bool Measures { get; set; }
    public bool Sessions { get; set; }
    public bool Photos { get; set; }
}

/// <summary>Conversation avec le coach en cours, du plus ancien message au plus récent.</summary>
public class MyConversationDto
{
    public MyCoachDto? Coach { get; set; }      // null : pas de suivi en cours, donc personne à qui écrire
    public List<MessageResponse> Messages { get; set; } = new();
    public bool HasOlder { get; set; }
}

public class MyMessageRequest
{
    [Required, MaxLength(5000)] public string Text { get; set; } = string.Empty;
}

public class MyMacrosDto
{
    public decimal Calories { get; set; }
    public decimal Proteins { get; set; }
    public decimal Carbs { get; set; }
    public decimal Fats { get; set; }
}

public class MySessionDto
{
    public int Id { get; set; }
    public DateTime Date { get; set; }
    public string? Time { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? EstimatedMinutes { get; set; }
    public int ExerciseCount { get; set; }
    public bool Done { get; set; }
    public int? DurationMinutes { get; set; }
    public string? Effort { get; set; }
}

public class MySessionDetailDto : MySessionDto
{
    public string? Description { get; set; }
    public string? Note { get; set; }
    /// <summary>Faux pour une séance d'un ancien coach : consultable, plus modifiable.</summary>
    public bool CanEdit { get; set; }
    public List<MyExerciseDto> Exercises { get; set; } = new();
    public List<SetLogDto> Sets { get; set; } = new();
}

public class MyExerciseDto
{
    public int ExerciseTemplateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Sets { get; set; }
    public int Reps { get; set; }
    public int RestSeconds { get; set; }
    public string? Notes { get; set; }
    public string? Instructions { get; set; }
    public string? VideoUrl { get; set; }
    /// <summary>Charge la plus lourde de la dernière séance où cet exercice a été fait.</summary>
    public decimal? LastWeightKg { get; set; }
}

public class SetLogDto
{
    public int ExerciseTemplateId { get; set; }
    public string ExerciseName { get; set; } = string.Empty;
    public int SetNumber { get; set; }
    public decimal? WeightKg { get; set; }
    public int? Reps { get; set; }
}

public class MyMealDto
{
    public int Id { get; set; }
    public DateTime Date { get; set; }
    public string? Time { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Eaten { get; set; }
    /// <summary>Repas libre décidé par le coach : ni aliments ni macros imposés.</summary>
    public bool FreeMeal { get; set; }
    public string? CoachNote { get; set; }
    public List<MyIngredientDto> Ingredients { get; set; } = new();
    public MyMacrosDto? Macros { get; set; }    // null si un aliment n'est pas encore calculé
}

public class MyIngredientDto
{
    public string Name { get; set; } = string.Empty;
    public decimal Grams { get; set; }
}

public class FinishSessionRequest
{
    [Range(0, 600)] public int DurationMinutes { get; set; }
    [MaxLength(300)] public List<FinishedSetDto> Sets { get; set; } = new();
}

public class FinishedSetDto
{
    public int ExerciseTemplateId { get; set; }
    [Range(1, 50)] public int SetNumber { get; set; }
    [Range(0, 999)] public decimal? WeightKg { get; set; }
    [Range(0, 999)] public int? Reps { get; set; }
}

public class SessionFeedbackRequest
{
    [RegularExpression("^(Easy|Ok|Hard)$")] public string? Effort { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
}

public class MealEatenRequest
{
    public bool Eaten { get; set; }
}
