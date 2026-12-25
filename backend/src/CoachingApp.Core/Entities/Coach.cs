using System.Text.Json.Serialization;
using CoachingApp.Core.Enums;

namespace CoachingApp.Core.Entities;

public class Coach
{
    public int CoachId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    // Vide pour un compte créé avec Google (connexion par mot de passe refusée tant qu'il n'en a pas défini un).
    [JsonIgnore] public string PasswordHash { get; set; } = string.Empty;
    public string? ProfilePicture { get; set; }
    public string? Bio { get; set; }
    public string? Specialization { get; set; }
    public int? SubscriptionTierId { get; set; }
    public DateTime? SubscriptionStartDate { get; set; }
    public DateTime? SubscriptionEndDate { get; set; }
    public bool IsEmailVerified { get; set; } = false;
    public bool IsPhoneVerified { get; set; } = false;
    [JsonIgnore] public string? VerificationCode { get; set; }
    [JsonIgnore] public DateTime? VerificationCodeExpiry { get; set; }

    /// <summary>Identifiant stable du compte Google rattaché (claim « sub »), null sans Google.</summary>
    [JsonIgnore] public string? GoogleSubject { get; set; }

    // Mot de passe oublié : code à 6 chiffres stocké haché, valable 10 minutes, 5 essais au plus.
    [JsonIgnore] public string? PasswordResetCodeHash { get; set; }
    [JsonIgnore] public DateTime? PasswordResetExpiry { get; set; }
    [JsonIgnore] public int PasswordResetAttempts { get; set; }
    [JsonIgnore] public DateTime? PasswordResetRequestedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;

    // Navigation properties
    public SubscriptionTier? SubscriptionTier { get; set; }
    public ICollection<CoachClient> CoachClients { get; set; } = new List<CoachClient>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}
