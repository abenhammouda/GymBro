using CoachingApp.Core.Enums;

namespace CoachingApp.Core.Entities;

public class CoachClient
{
    public int CoachClientId { get; set; }
    public int CoachId { get; set; }
    public int AdherentId { get; set; }
    public CoachClientStatus Status { get; set; } = CoachClientStatus.Active;
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }           // date de fin de la souscription
    public string? InactiveReason { get; set; }      // raison du passage en Inactive
    public string? GoalSummary { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>L'adhérent a arrêté lui-même : son coach ne peut pas relancer le suivi sans nouvelle invitation.</summary>
    public bool EndedByAdherent { get; set; }

    // Partage du suivi précédent, choisi par l'adhérent en acceptant (B-011).
    // HistorySharedUntil null : premier coach ou relation d'avant B-011, il n'y a rien à restreindre.
    public DateTime? HistorySharedUntil { get; set; }
    public bool ShareMeasures { get; set; }
    public bool ShareSessions { get; set; }
    public bool SharePhotos { get; set; }

    // Navigation properties
    public Coach Coach { get; set; } = null!;
    public Adherent Adherent { get; set; } = null!;
    public ICollection<Program> Programs { get; set; } = new List<Program>();
    public ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();
    public ICollection<MacroPlan> MacroPlans { get; set; } = new List<MacroPlan>();
}

