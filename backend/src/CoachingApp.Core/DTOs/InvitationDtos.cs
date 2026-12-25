using System.ComponentModel.DataAnnotations;

namespace CoachingApp.Core.DTOs;

public class CreateInvitationRequest
{
    [Required, MaxLength(80)] public string FirstName { get; set; } = string.Empty;
    /// <summary>Vide : le coach partage le lien lui-même.</summary>
    [EmailAddress, MaxLength(255)] public string? Email { get; set; }
    [MaxLength(500)] public string? Message { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? PlannedEndDate { get; set; }
}

/// <summary>Invitation vue par son coach. Status : Pending, Expired, Canceled, Declined, Accepted.</summary>
public class InvitationDto
{
    public int InvitationId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

/// <summary>Réponse à la création : le seul moment où le jeton du lien est connu.</summary>
public class CreatedInvitationDto : InvitationDto
{
    public string Token { get; set; } = string.Empty;
    public bool EmailSent { get; set; }
}

/// <summary>Invitation vue par la personne qui a le lien. Le coach n'est décrit que si elle est encore valable.</summary>
public class InvitationPublicDto
{
    public string Status { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Message { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? PlannedEndDate { get; set; }
    public int? CoachId { get; set; }
    public string? CoachName { get; set; }
    public string? CoachSpecialization { get; set; }
    public string? CoachPicture { get; set; }
}

public class DeclineInvitationRequest
{
    [Required] public string Token { get; set; } = string.Empty;
}

public class AcceptInvitationRequest
{
    [Required] public string Token { get; set; } = string.Empty;
    /// <summary>L'adhérent a confirmé qu'il termine avec son coach actuel.</summary>
    public bool EndCurrentCoach { get; set; }
    // Ce que le nouveau coach verra du suivi précédent. Sans effet s'il n'y a jamais eu d'autre coach.
    public bool ShareMeasures { get; set; }
    public bool ShareSessions { get; set; }
    public bool SharePhotos { get; set; }
}

/// <summary>Suivi précédent, limité à ce que l'adhérent a accepté de partager. Ne nomme jamais l'ancien coach.</summary>
public class SharedHistoryDto
{
    public List<SharedProgressDto> Progress { get; set; } = new();
    public List<SharedSessionDto> Sessions { get; set; } = new();
}

public class SharedProgressDto
{
    public DateTime Date { get; set; }
    public decimal? Weight { get; set; }
    public List<ProgressPhotoDto> Photos { get; set; } = new();
}

public class SharedSessionDto
{
    public DateTime Date { get; set; }
    public string Name { get; set; } = string.Empty;
}
