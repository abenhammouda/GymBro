using CoachingApp.Core.DTOs;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoachingApp.API.Controllers;

/// <summary>Invitations d'adhérents (B-011).</summary>
[ApiController]
[Route("api/invitations")]
[Authorize]
public class InvitationsController : ControllerBase
{
    private readonly InvitationService _service;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _env;

    public InvitationsController(InvitationService service, IConfiguration configuration, IWebHostEnvironment env)
    {
        _service = service;
        _configuration = configuration;
        _env = env;
    }

    /// <summary>Crée une invitation et l'envoie par e-mail si une adresse est donnée.</summary>
    [Authorize(Roles = "Coach")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateInvitationRequest request)
    {
        if (AccessControlService.CoachId(User) is not int coachId) return Forbid();
        var webUrl = _configuration["App:WebUrl"]?.Trim();
        if (string.IsNullOrEmpty(webUrl)) webUrl = _env.IsDevelopment() ? "http://localhost:5173" : null;
        return await Answer(async () => Ok(await _service.CreateAsync(coachId, request, webUrl)));
    }

    [Authorize(Roles = "Coach")]
    [HttpGet]
    public async Task<IActionResult> GetMine()
        => AccessControlService.CoachId(User) is int coachId ? Ok(await _service.GetForCoachAsync(coachId)) : Forbid();

    [Authorize(Roles = "Coach")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Cancel(int id)
    {
        if (AccessControlService.CoachId(User) is not int coachId) return Forbid();
        return await Answer(async () => { await _service.CancelAsync(coachId, id); return NoContent(); });
    }

    /// <summary>Contenu de l'invitation pour qui a le lien, avant même d'avoir un compte.</summary>
    [AllowAnonymous]
    [HttpGet("by-token/{token}")]
    public Task<IActionResult> GetByToken(string token) => Answer(async () => Ok(await _service.GetByTokenAsync(token)));

    [AllowAnonymous]
    [HttpPost("decline")]
    public Task<IActionResult> Decline([FromBody] DeclineInvitationRequest request)
        => Answer(async () => { await _service.DeclineAsync(request.Token); return NoContent(); });

    /// <summary>L'adhérent connecté accepte : le suivi démarre.</summary>
    [Authorize(Roles = "Adherent")]
    [HttpPost("accept")]
    public async Task<IActionResult> Accept([FromBody] AcceptInvitationRequest request)
    {
        if (AccessControlService.AdherentId(User) is not int adherentId) return Forbid();
        return await Answer(async () =>
        {
            var relation = await _service.AcceptAsync(adherentId, request);
            return Ok(new { relation.CoachClientId, relation.StartDate, relation.EndDate });
        });
    }

    /// <summary>
    /// Traduit un refus métier en réponse { code, message }. Fait ici et non dans un filtre :
    /// sinon Visual Studio met l'API en pause à chaque refus (« exception non gérée par l'utilisateur »).
    /// </summary>
    private async Task<IActionResult> Answer(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (InvitationException e)
        {
            return StatusCode(e.Status, new { code = e.Code, message = e.Message });
        }
    }
}
