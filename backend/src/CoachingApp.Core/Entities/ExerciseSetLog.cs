namespace CoachingApp.Core.Entities;

/// <summary>
/// Série réellement faite par l'adhérent (B-012). Le nom de l'exercice est recopié, sans clé étrangère :
/// le coach peut modifier ou supprimer l'exercice sans effacer l'historique.
/// </summary>
public class ExerciseSetLog
{
    public int ExerciseSetLogId { get; set; }
    public int ScheduledWorkoutSessionId { get; set; }
    public int ExerciseTemplateId { get; set; }
    public string ExerciseName { get; set; } = string.Empty;
    public int ExerciseOrder { get; set; }
    public int SetNumber { get; set; }
    public decimal? WeightKg { get; set; }
    public int? Reps { get; set; }

    public ScheduledWorkoutSession ScheduledWorkoutSession { get; set; } = null!;
}
