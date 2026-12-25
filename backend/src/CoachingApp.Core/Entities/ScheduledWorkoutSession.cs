namespace CoachingApp.Core.Entities
{
    public class ScheduledWorkoutSession
    {
        public int ScheduledWorkoutSessionId { get; set; }
        public int WorkoutSessionId { get; set; }
        public int AdherentId { get; set; }
        public DateTime ScheduledDate { get; set; }
        public TimeSpan? ScheduledTime { get; set; }
        public string Status { get; set; } = "scheduled"; // scheduled, completed, cancelled
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Rempli par l'adhérent quand il termine la séance (B-012)
        public DateTime? CompletedAt { get; set; }
        public int? DurationMinutes { get; set; }
        public string? Effort { get; set; } // Easy, Ok, Hard
        public string? AdherentNote { get; set; }

        // Navigation properties
        public WorkoutSession WorkoutSession { get; set; } = null!;
        public Adherent Adherent { get; set; } = null!;
        public ICollection<ExerciseSetLog> SetLogs { get; set; } = new List<ExerciseSetLog>();
    }
}
