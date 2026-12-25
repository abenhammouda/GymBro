using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Data;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CoachClientsController : ControllerBase
{
    private readonly CoachingDbContext _context;
    private readonly ILogger<CoachClientsController> _logger;
    private readonly MacroPlanService _macroPlanService;
    private readonly WeeklyProgressService _weeklyProgressService;
    private readonly AccessControlService _access;
    private readonly InvitationService _invitations;

    public CoachClientsController(
        CoachingDbContext context,
        ILogger<CoachClientsController> logger,
        MacroPlanService macroPlanService,
        WeeklyProgressService weeklyProgressService,
        AccessControlService access,
        InvitationService invitations)
    {
        _context = context;
        _logger = logger;
        _macroPlanService = macroPlanService;
        _weeklyProgressService = weeklyProgressService;
        _access = access;
        _invitations = invitations;
    }

    /// <summary>Relations de la personne connectée, côté coach ou côté adhérent.</summary>
    [HttpGet]
    public async Task<IActionResult> GetCoachClients()
    {
        try
        {
            int? coachId = AccessControlService.CoachId(User), adherentId = AccessControlService.AdherentId(User);
            var coachClients = await _context.CoachClients
                .Where(cc => (coachId != null && cc.CoachId == coachId) || (adherentId != null && cc.AdherentId == adherentId))
                .Include(cc => cc.Coach)
                .Include(cc => cc.Adherent)
                .Select(cc => new
                {
                    cc.CoachClientId,
                    cc.CoachId,
                    CoachName = cc.Coach.Name,
                    cc.AdherentId,
                    AdherentName = cc.Adherent.Name,
                    Status = cc.Status.ToString(),
                    cc.StartDate,
                    cc.GoalSummary
                })
                .ToListAsync();

            return Ok(coachClients);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting CoachClients");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    /// <summary>
    /// Retourne les clients du coach connecté, filtrés par statut.
    /// ?status=Active | Paused | Inactive | (vide = tous)
    /// </summary>
    [Authorize(Roles = "Coach")]
    [HttpGet("my-clients")]
    public async Task<IActionResult> GetMyClients([FromQuery] string? status = null)
    {
        try
        {
            var coachIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (coachIdClaim == null) return Unauthorized();
            var coachId = int.Parse(coachIdClaim.Value);

            var query = _context.CoachClients
                .Include(cc => cc.Adherent)
                .Where(cc => cc.CoachId == coachId);

            if (!string.IsNullOrEmpty(status) && Enum.TryParse<CoachClientStatus>(status, true, out var statusEnum))
                query = query.Where(cc => cc.Status == statusEnum);

            var clients = await query
                .Select(cc => new ClientSummaryDto
                {
                    CoachClientId = cc.CoachClientId,
                    AdherentId = cc.Adherent.AdherentId,
                    AdherentName = cc.Adherent.Name,
                    AdherentEmail = cc.Adherent.Email,
                    ProfilePicture = cc.Adherent.ProfilePicture,
                    Age = cc.Adherent.DateOfBirth.HasValue
                        ? DateTime.UtcNow.Year - cc.Adherent.DateOfBirth.Value.Year
                        : null,
                    Gender = cc.Adherent.Gender,
                    Height = cc.Adherent.Height,
                    Status = cc.Status.ToString(),
                    StartDate = cc.StartDate,
                    EndDate = cc.EndDate,
                    GoalSummary = cc.GoalSummary,
                    LastWeight = cc.HistorySharedUntil == null || cc.ShareMeasures ? cc.Adherent.InitialWeight : null,
                    NutritionGoal = cc.Adherent.NutritionGoal.HasValue
                        ? cc.Adherent.NutritionGoal.Value.ToString()
                        : null,
                    CaloriesDelta = cc.Adherent.CaloriesDelta
                })
                .ToListAsync();

            return Ok(clients);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting coach's clients");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    /// <summary>
    /// Profil complet d'un client : infos intake, progrès hebdo, macros. Réservé à son coach (contient ses notes privées).
    /// </summary>
    [Authorize(Roles = "Coach")]
    [HttpGet("{coachClientId}/profile")]
    public async Task<IActionResult> GetClientProfile(int coachClientId)
    {
        if (!await _access.CanAccessRelationAsync(User, coachClientId)) return NotFound(new { message = "Client introuvable" });

        try
        {
            var cc = await _context.CoachClients
                .Include(c => c.Adherent)
                    .ThenInclude(a => a.IntakePhotos)
                .FirstOrDefaultAsync(c => c.CoachClientId == coachClientId);

            if (cc == null) return NotFound(new { message = "Client introuvable" });

            var adherent = cc.Adherent;
            var age = adherent.DateOfBirth.HasValue
                ? DateTime.UtcNow.Year - adherent.DateOfBirth.Value.Year : (int?)null;

            var currentMacros = await _macroPlanService.GetCurrentMacroPlanAsync(coachClientId);
            var weeklyProgress = await _weeklyProgressService.GetWeeklyProgressAsync(coachClientId);
            // Données d'avant ce coach : seulement ce que l'adhérent a choisi de partager (B-011).
            var pastWeight = cc.HistorySharedUntil == null || cc.ShareMeasures;
            var pastPhotos = cc.HistorySharedUntil == null || cc.SharePhotos;

            var profile = new ClientProfileDto
            {
                CoachClientId = coachClientId,
                Status = cc.Status.ToString(),
                StartDate = cc.StartDate,
                EndDate = cc.EndDate,
                GoalSummary = cc.GoalSummary,
                Notes = cc.Notes,
                InactiveReason = cc.InactiveReason,
                CurrentMacroPlan = currentMacros,
                WeeklyProgress = weeklyProgress,
                SharedHistory = await _invitations.GetSharedHistoryAsync(cc),
                Adherent = new AdherentIntakeDto
                {
                    AdherentId = adherent.AdherentId,
                    Name = adherent.Name,
                    Email = adherent.Email,
                    ProfilePicture = adherent.ProfilePicture,
                    Age = age,
                    Gender = adherent.Gender,
                    Height = adherent.Height,
                    InitialWeight = pastWeight ? adherent.InitialWeight : null,
                    WorkNature = adherent.WorkNature?.ToString(),
                    GoalType = adherent.GoalType?.ToString(),
                    IntakePhotos = adherent.IntakePhotos.Where(p => pastPhotos || p.UploadedAt >= cc.HistorySharedUntil).Select(p => new IntakePhotoDto
                    {
                        IntakePhotoId = p.IntakePhotoId,
                        PhotoUrl = p.PhotoUrl,
                        PhotoType = p.PhotoType.ToString()
                    }).ToList()
                }
            };

            return Ok(profile);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting client profile {CoachClientId}", coachClientId);
            return StatusCode(500, new { message = "Erreur interne" });
        }
    }

    /// <summary>
    /// Le coach change le statut d'un client (Actif / En Pause / Inactif).
    /// </summary>
    [Authorize(Roles = "Coach")]
    [HttpPatch("{coachClientId}/status")]
    public async Task<IActionResult> UpdateClientStatus(int coachClientId, [FromBody] UpdateClientStatusRequest request)
    {
        if (!await _access.CanAccessRelationAsync(User, coachClientId)) return NotFound(new { message = "Client introuvable" });

        try
        {
            var cc = await _context.CoachClients.FindAsync(coachClientId);
            if (cc == null) return NotFound(new { message = "Client introuvable" });

            if (!Enum.TryParse<CoachClientStatus>(request.Status, true, out var newStatus))
                return BadRequest(new { message = "Statut invalide. Valeurs acceptées: Active, Paused, Inactive" });

            if (InvitationService.IsOngoing(newStatus) && !InvitationService.IsOngoing(cc.Status))
            {
                await _invitations.EnsureCanResumeAsync(cc);
                cc.EndDate = null;
                cc.InactiveReason = null;
            }

            cc.Status = newStatus;
            if (newStatus == CoachClientStatus.Inactive)
            {
                cc.InactiveReason = request.InactiveReason;
                cc.EndDate = request.EndDate ?? DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            return Ok(new { message = "Statut mis à jour", status = cc.Status.ToString() });
        }
        catch (InvitationException ex)
        {
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating client status {CoachClientId}", coachClientId);
            return StatusCode(500, new { message = "Erreur interne" });
        }
    }
}
