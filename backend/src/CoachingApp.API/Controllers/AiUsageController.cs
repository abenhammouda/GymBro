using System.Security.Claims;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoachingApp.API.Controllers;

[Authorize(Roles = "Coach")]
[ApiController]
[Route("api/ai-usage")]
public class AiUsageController : ControllerBase
{
    private readonly AiQuotaService _quota;

    public AiUsageController(AiQuotaService quota)
    {
        _quota = quota;
    }

    /// <summary>Quota IA du coach connecté pour le mois civil UTC courant.</summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetMyUsage()
    {
        var claim = User.FindFirst("CoachId")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(claim, out var coachId))
            return Unauthorized();

        var s = await _quota.GetStatusAsync(coachId);
        return Ok(new
        {
            used = s.Used,
            limit = s.Limit,
            remaining = s.Remaining,
            periodStart = s.PeriodStart,
            periodEnd = s.PeriodEnd
        });
    }
}
