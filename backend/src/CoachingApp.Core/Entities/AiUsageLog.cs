using CoachingApp.Core.Enums;

namespace CoachingApp.Core.Entities;

/// <summary>
/// Une ligne = un appel IA réellement envoyé au fournisseur (réussi ou non).
/// </summary>
public class AiUsageLog
{
    public int AiUsageLogId { get; set; }
    public int CoachId { get; set; }
    public AiFeature Feature { get; set; }
    public string Model { get; set; } = string.Empty;
    public bool Success { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Coach Coach { get; set; } = null!;
}
