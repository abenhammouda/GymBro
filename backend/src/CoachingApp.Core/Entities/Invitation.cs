namespace CoachingApp.Core.Entities;

/// <summary>Invitation d'un adhérent par un coach (B-011). Le lien n'est pas en base : seule son empreinte l'est.</summary>
public class Invitation
{
    public int InvitationId { get; set; }
    public int CoachId { get; set; }
    public string TokenHash { get; set; } = string.Empty; // SHA-256 du jeton du lien
    public string FirstName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Message { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? PlannedEndDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? CanceledAt { get; set; }
    public DateTime? DeclinedAt { get; set; }
    public DateTime? AcceptedAt { get; set; }

    public Coach Coach { get; set; } = null!;
}
