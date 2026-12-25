using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CoachingApp.Core.DTOs;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Services;
using System.Security.Claims;

namespace CoachingApp.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ScheduledWorkoutSessionsController : ControllerBase
    {
        private readonly IScheduledWorkoutSessionService _service;
        private readonly AccessControlService _access;

        public ScheduledWorkoutSessionsController(IScheduledWorkoutSessionService service, AccessControlService access)
        {
            _service = service;
            _access = access;
        }

        private int GetCoachId()
        {
            var coachIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.Parse(coachIdClaim ?? "0");
        }

        [HttpGet("client/{adherentId}")]
        public async Task<ActionResult<List<ScheduledWorkoutSessionResponse>>> GetClientScheduledSessions(int adherentId)
        {
            if (!await _access.CanAccessAdherentAsync(User, adherentId)) return NotFound(new { message = "Client introuvable" });

            try
            {
                var sessions = await _service.GetScheduledSessionsByAdherentAsync(adherentId, AccessControlService.CoachId(User));
                return Ok(sessions);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled sessions", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpGet("coach")]
        public async Task<ActionResult<List<ScheduledWorkoutSessionResponse>>> GetCoachScheduledSessions(
            [FromQuery] DateTime? startDate = null,
            [FromQuery] DateTime? endDate = null)
        {
            try
            {
                var coachId = GetCoachId();
                var sessions = await _service.GetScheduledSessionsByCoachAsync(coachId, startDate, endDate);
                return Ok(sessions);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled sessions", error = ex.Message });
            }
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<ScheduledWorkoutSessionResponse>> GetScheduledSession(int id)
        {
            if (!await _access.CanAccessScheduledWorkoutAsync(User, id)) return NotFound(new { message = "Séance introuvable" });

            try
            {
                var session = await _service.GetScheduledSessionByIdAsync(id);
                
                if (session == null)
                {
                    return NotFound(new { message = $"Scheduled session with ID {id} not found" });
                }

                return Ok(session);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled session", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpPost]
        public async Task<ActionResult<ScheduledWorkoutSessionResponse>> CreateScheduledSession(
            [FromBody] CreateScheduledWorkoutRequest request)
        {
            if (!await _access.OwnsWorkoutSessionAsync(User, request.WorkoutSessionId)) return NotFound(new { message = "Séance introuvable" });
            if (!await _access.CoachHasClientsAsync(User, [request.AdherentId])) return NotFound(new { message = "Client introuvable" });

            try
            {
                var session = await _service.CreateScheduledSessionAsync(request);
                return CreatedAtAction(nameof(GetScheduledSession), new { id = session.ScheduledWorkoutSessionId }, session);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error creating scheduled session", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpPost("bulk-schedule")]
        public async Task<ActionResult<List<ScheduledWorkoutSessionResponse>>> BulkScheduleSessions(
            [FromBody] BulkScheduleRequest request)
        {
            if (!await _access.OwnsWorkoutSessionAsync(User, request.WorkoutSessionId)) return NotFound(new { message = "Séance introuvable" });
            if (!await _access.CoachHasClientsAsync(User, [request.AdherentId])) return NotFound(new { message = "Client introuvable" });

            try
            {
                var sessions = await _service.BulkScheduleSessionsAsync(request);
                return Ok(sessions);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error bulk scheduling sessions", error = ex.Message });
            }
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<ScheduledWorkoutSessionResponse>> UpdateScheduledSession(
            int id,
            [FromBody] UpdateScheduledWorkoutRequest request)
        {
            if (!await _access.CanAccessScheduledWorkoutAsync(User, id)) return NotFound(new { message = "Séance introuvable" });

            try
            {
                // L'adhérent coche ce qu'il a fait ; seul son coach déplace la date ou l'heure.
                var session = AccessControlService.AdherentId(User) != null
                    ? await _service.UpdateScheduledSessionStatusAsync(id, request.Status)
                    : await _service.UpdateScheduledSessionAsync(id, request);
                return Ok(session);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error updating scheduled session", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpDelete("{id}")]
        public async Task<ActionResult> DeleteScheduledSession(int id)
        {
            if (!await _access.CanAccessScheduledWorkoutAsync(User, id)) return NotFound(new { message = "Séance introuvable" });

            try
            {
                var result = await _service.DeleteScheduledSessionAsync(id);
                
                if (!result)
                {
                    return NotFound(new { message = $"Scheduled session with ID {id} not found" });
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error deleting scheduled session", error = ex.Message });
            }
        }
    }
}
