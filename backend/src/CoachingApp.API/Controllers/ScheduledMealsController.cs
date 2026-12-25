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
    public class ScheduledMealsController : ControllerBase
    {
        private readonly IScheduledMealService _service;
        private readonly AccessControlService _access;

        public ScheduledMealsController(IScheduledMealService service, AccessControlService access)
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
        public async Task<ActionResult<List<ScheduledMealResponse>>> GetClientScheduledMeals(int adherentId)
        {
            if (!await _access.CanAccessAdherentAsync(User, adherentId)) return NotFound(new { message = "Client introuvable" });

            try
            {
                var meals = await _service.GetScheduledMealsByAdherentAsync(adherentId, AccessControlService.CoachId(User));
                return Ok(meals);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled meals", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpGet("coach")]
        public async Task<ActionResult<List<ScheduledMealResponse>>> GetCoachScheduledMeals(
            [FromQuery] DateTime? startDate = null,
            [FromQuery] DateTime? endDate = null)
        {
            try
            {
                var coachId = GetCoachId();
                var meals = await _service.GetScheduledMealsByCoachAsync(coachId, startDate, endDate);
                return Ok(meals);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled meals", error = ex.Message });
            }
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<ScheduledMealResponse>> GetScheduledMeal(int id)
        {
            if (!await _access.CanAccessScheduledMealAsync(User, id)) return NotFound(new { message = "Repas introuvable" });

            try
            {
                var meal = await _service.GetScheduledMealByIdAsync(id);
                
                if (meal == null)
                {
                    return NotFound(new { message = $"Scheduled meal with ID {id} not found" });
                }

                return Ok(meal);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving scheduled meal", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpPost]
        public async Task<ActionResult<ScheduledMealResponse>> CreateScheduledMeal(
            [FromBody] CreateScheduledMealRequest request)
        {
            if (!await _access.OwnsMealAsync(User, request.MealId)) return NotFound(new { message = "Repas introuvable" });
            if (!await _access.CoachHasClientsAsync(User, [request.AdherentId])) return NotFound(new { message = "Client introuvable" });

            try
            {
                var meal = await _service.CreateScheduledMealAsync(request);
                return CreatedAtAction(nameof(GetScheduledMeal), new { id = meal.ScheduledMealId }, meal);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error creating scheduled meal", error = ex.Message });
            }
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<ScheduledMealResponse>> UpdateScheduledMeal(
            int id,
            [FromBody] UpdateScheduledMealRequest request)
        {
            if (!await _access.CanAccessScheduledMealAsync(User, id)) return NotFound(new { message = "Repas introuvable" });

            try
            {
                // L'adhérent coche ce qu'il a fait ; seul son coach déplace la date ou l'heure.
                var meal = AccessControlService.AdherentId(User) != null
                    ? await _service.UpdateScheduledMealStatusAsync(id, request.Status)
                    : await _service.UpdateScheduledMealAsync(id, request);
                return Ok(meal);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error updating scheduled meal", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpDelete("{id}")]
        public async Task<ActionResult> DeleteScheduledMeal(int id)
        {
            if (!await _access.CanAccessScheduledMealAsync(User, id)) return NotFound(new { message = "Repas introuvable" });

            try
            {
                var result = await _service.DeleteScheduledMealAsync(id);
                if (!result)
                    return NotFound(new { message = $"Scheduled meal with ID {id} not found" });
                return NoContent();
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error deleting scheduled meal", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpPost("{id}/override")]
        public async Task<ActionResult<MealOverrideInfo>> CreateOverride(int id, [FromBody] CreateMealOverrideRequest request)
        {
            if (!await _access.CanAccessScheduledMealAsync(User, id)) return NotFound(new { message = "Repas introuvable" });
            if (request.ReplacementMealId is int mealId && !await _access.OwnsMealAsync(User, mealId))
                return NotFound(new { message = "Repas de remplacement introuvable" });

            try
            {
                var result = await _service.CreateOverrideAsync(id, request);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error creating meal override", error = ex.Message });
            }
        }

        [Authorize(Roles = "Coach")]
        [HttpDelete("{id}/override")]
        public async Task<ActionResult> DeleteOverride(int id)
        {
            if (!await _access.CanAccessScheduledMealAsync(User, id)) return NotFound(new { message = "Repas introuvable" });

            try
            {
                var result = await _service.DeleteOverrideAsync(id);
                if (!result)
                    return NotFound(new { message = $"No override found for scheduled meal {id}" });
                return NoContent();
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error deleting meal override", error = ex.Message });
            }
        }
    }
}
