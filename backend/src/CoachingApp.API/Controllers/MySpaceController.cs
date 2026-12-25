using CoachingApp.Core.DTOs;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoachingApp.API.Controllers;

/// <summary>Espace web de l'adhérent (B-012). L'adhérent vient toujours du token : aucune route ne prend son numéro.</summary>
[ApiController]
[Route("api/my")]
[Authorize(Roles = "Adherent")]
public class MySpaceController : ControllerBase
{
    private readonly MySpaceService _service;

    public MySpaceController(MySpaceService service) => _service = service;

    // Le rôle est vérifié avant : 0 ne correspond à personne.
    private int Me => AccessControlService.AdherentId(User) ?? 0;

    /// <param name="start">Premier jour affiché, choisi par le site (le serveur ne connaît pas le fuseau de l'adhérent).</param>
    [HttpGet("week")]
    public async Task<IActionResult> GetWeek([FromQuery] DateTime start)
        => start.Year is < 2000 or > 2100 ? BadRequest(new { message = "Date invalide" }) : Ok(await _service.GetWeekAsync(Me, start));

    [HttpGet("sessions/{id}")]
    public async Task<IActionResult> GetSession(int id)
        => await _service.GetSessionAsync(Me, id) is { } session ? Ok(session) : NotFound(new { message = "Séance introuvable" });

    [HttpPost("sessions/{id}/finish")]
    public async Task<IActionResult> FinishSession(int id, [FromBody] FinishSessionRequest request)
        => await _service.FinishSessionAsync(Me, id, request) ? NoContent() : NotFound(new { message = "Séance introuvable" });

    [HttpPut("sessions/{id}/feedback")]
    public async Task<IActionResult> SetFeedback(int id, [FromBody] SessionFeedbackRequest request)
        => await _service.SetFeedbackAsync(Me, id, request) ? NoContent() : NotFound(new { message = "Séance introuvable" });

    /// <summary>Page « Mon coach ». Sans suivi en cours : 204.</summary>
    [HttpGet("coach")]
    public async Task<IActionResult> GetCoach()
        => await _service.GetCoachAsync(Me) is { } coach ? Ok(coach) : NoContent();

    /// <summary>Conversation avec le coach en cours, la seule où l'adhérent peut écrire.</summary>
    /// <param name="before">Pour remonter : numéro du plus ancien message déjà affiché.</param>
    [HttpGet("messages")]
    public async Task<IActionResult> GetMessages([FromQuery] int? before) => Ok(await _service.GetConversationAsync(Me, before));

    [HttpPost("messages")]
    public async Task<IActionResult> SendMessage([FromBody] MyMessageRequest request)
        => await _service.SendMessageAsync(Me, request.Text) is { } message
            ? Ok(message)
            : Conflict(new { message = "Tu n'as pas de coach en ce moment." });

    [HttpPut("messages/read")]
    public async Task<IActionResult> MarkMessagesAsRead()
    {
        await _service.MarkMessagesAsReadAsync(Me);
        return NoContent();
    }

    [HttpGet("messages/unread-count")]
    public async Task<IActionResult> GetUnreadCount() => Ok(new { count = await _service.GetUnreadCountAsync(Me) });

    [HttpPut("meals/{id}/eaten")]
    public async Task<IActionResult> SetMealEaten(int id, [FromBody] MealEatenRequest request)
        => await _service.SetMealEatenAsync(Me, id, request.Eaten) ? NoContent() : NotFound(new { message = "Repas introuvable" });
}
