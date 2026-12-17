using CoachingApp.Core.DTOs;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace CoachingApp.API.Controllers;

[Authorize(Roles = "Coach")]
[ApiController]
[Route("api/meals")]
public class MealsController : ControllerBase
{
    private readonly MealService _mealService;

    public MealsController(MealService mealService)
    {
        _mealService = mealService;
    }

    private int GetCoachId()
    {
        var claim = User.FindFirst("CoachId")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(claim, out var coachId))
            throw new UnauthorizedAccessException("Coach ID not found in token");
        return coachId;
    }

    [HttpGet]
    public async Task<ActionResult<List<MealResponse>>> GetMeals([FromQuery] int tabId)
    {
        var meals = await _mealService.GetMealsByTabAsync(tabId);
        return Ok(meals);
    }

    [HttpPost]
    public async Task<ActionResult<MealResponse>> CreateMeal(
        [FromForm] string mealData,
        [FromForm] IFormFile? imageFile)
    {
        try
        {
            var request = JsonSerializer.Deserialize<CreateMealRequest>(mealData, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (request == null)
                return BadRequest("Invalid meal data");

            var meal = await _mealService.CreateMealAsync(request, imageFile, GetCoachId());
            return CreatedAtAction(nameof(GetMeals), new { tabId = meal.MealTabId }, meal);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<MealResponse>> UpdateMeal(
        int id,
        [FromForm] string mealData,
        [FromForm] IFormFile? imageFile)
    {
        try
        {
            var request = JsonSerializer.Deserialize<UpdateMealRequest>(mealData, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (request == null)
                return BadRequest("Invalid meal data");

            var meal = await _mealService.UpdateMealAsync(id, request, imageFile);
            
            if (meal == null)
                return NotFound();

            return Ok(meal);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeal(int id)
    {
        var result = await _mealService.DeleteMealAsync(id);

        if (!result)
            return NotFound();

        return NoContent();
    }

    /// <summary>
    /// Vérification gratuite avant le calcul des macros : renvoie les ingrédients inconnus (ni en cache ni
    /// dans CIQUAL). Liste vide → le calcul ne consommera pas de quota IA, inutile de demander au coach.
    /// </summary>
    [HttpPost("check-ingredients")]
    public async Task<ActionResult<CheckIngredientsResponse>> CheckIngredients([FromBody] CheckIngredientsRequest request, CancellationToken ct)
    {
        if (request?.Names == null) return BadRequest("Invalid request");
        var unknown = await _mealService.FindUnknownIngredientsAsync(request.Names, ct);
        return Ok(new CheckIngredientsResponse(unknown));
    }

    [HttpPost("{id}/calculate-macros")]
    public async Task<ActionResult<MealResponse>> CalculateMacros(int id)
    {
        try
        {
            var meal = await _mealService.CalculateMacrosAsync(id, GetCoachId());
            if (meal == null) return NotFound();
            return Ok(meal);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id}/ingredients/{ingredientId}/macros")]
    public async Task<ActionResult<MealResponse>> SetIngredientMacros(int id, int ingredientId, [FromBody] ManualMacrosDto dto)
    {
        try
        {
            var meal = await _mealService.SetIngredientMacrosAsync(id, ingredientId, dto);
            if (meal == null) return NotFound();
            return Ok(meal);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
