using System.Security.Claims;
using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Qui a le droit de voir ou modifier quoi (B-010). L'identité vient toujours du token, jamais de la requête.
/// Les identifiants coach et adhérent se chevauchent (coach 5 et adhérent 5 sont deux personnes) :
/// le type d'utilisateur est donc vérifié à chaque fois. Token illisible : aucun accès.
/// Une relation terminée donne encore accès ; les limites après la fin du suivi relèvent de B-013.
/// </summary>
public class AccessControlService
{
    private readonly CoachingDbContext _db;

    public AccessControlService(CoachingDbContext db) => _db = db;

    /// <summary>Identifiant du coach connecté, null si l'appelant n'est pas un coach.</summary>
    public static int? CoachId(ClaimsPrincipal? user) => IdOf(user, SenderType.Coach);

    /// <summary>Identifiant de l'adhérent connecté, null si l'appelant n'est pas un adhérent.</summary>
    public static int? AdherentId(ClaimsPrincipal? user) => IdOf(user, SenderType.Adherent);

    private static int? IdOf(ClaimsPrincipal? user, SenderType type)
        => user?.FindFirst("UserType")?.Value == type.ToString()
           && int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    /// <summary>Le coach ou l'adhérent de cette relation.</summary>
    public Task<bool> CanAccessRelationAsync(ClaimsPrincipal? user, int coachClientId)
    {
        int? coachId = CoachId(user), adherentId = AdherentId(user);
        return _db.CoachClients.AnyAsync(cc => cc.CoachClientId == coachClientId
            && ((coachId != null && cc.CoachId == coachId) || (adherentId != null && cc.AdherentId == adherentId)));
    }

    /// <summary>L'adhérent lui-même, ou un coach qui a une relation avec lui.</summary>
    public async Task<bool> CanAccessAdherentAsync(ClaimsPrincipal? user, int adherentId)
        => AdherentId(user) == adherentId || await CoachHasClientsAsync(user, [adherentId]);

    /// <summary>Le coach connecté a une relation avec chacun de ces adhérents.</summary>
    public async Task<bool> CoachHasClientsAsync(ClaimsPrincipal? user, IEnumerable<int> adherentIds)
    {
        if (CoachId(user) is not int coachId) return false;
        var ids = adherentIds.Distinct().ToList();
        return await _db.CoachClients.Where(cc => cc.CoachId == coachId && ids.Contains(cc.AdherentId))
            .Select(cc => cc.AdherentId).Distinct().CountAsync() == ids.Count;
    }

    /// <summary>Le coach ou l'adhérent de cette conversation.</summary>
    public Task<bool> CanAccessConversationAsync(ClaimsPrincipal? user, int conversationId)
    {
        int? coachId = CoachId(user), adherentId = AdherentId(user);
        return _db.Conversations.AnyAsync(c => c.ConversationId == conversationId
            && ((coachId != null && c.CoachClient.CoachId == coachId)
                || (adherentId != null && c.CoachClient.AdherentId == adherentId)));
    }

    /// <summary>Le coach qui a planifié cette séance, ou l'adhérent à qui elle est destinée.</summary>
    public Task<bool> CanAccessScheduledWorkoutAsync(ClaimsPrincipal? user, int id)
    {
        int? coachId = CoachId(user), adherentId = AdherentId(user);
        return _db.ScheduledWorkoutSessions.AnyAsync(s => s.ScheduledWorkoutSessionId == id
            && ((coachId != null && s.WorkoutSession.CoachId == coachId)
                || (adherentId != null && s.AdherentId == adherentId)));
    }

    /// <summary>Le coach qui a planifié ce repas, ou l'adhérent à qui il est destiné.</summary>
    public Task<bool> CanAccessScheduledMealAsync(ClaimsPrincipal? user, int id)
    {
        int? coachId = CoachId(user), adherentId = AdherentId(user);
        return _db.ScheduledMeals.AnyAsync(s => s.ScheduledMealId == id
            && ((coachId != null && s.Meal.MealTab.CoachId == coachId)
                || (adherentId != null && s.AdherentId == adherentId)));
    }

    public async Task<bool> OwnsWorkoutSessionAsync(ClaimsPrincipal? user, int id)
        => CoachId(user) is int coachId
           && await _db.WorkoutSessions.AnyAsync(w => w.WorkoutSessionId == id && w.CoachId == coachId);

    public async Task<bool> OwnsMealTabAsync(ClaimsPrincipal? user, int id)
        => CoachId(user) is int coachId
           && await _db.MealTabs.AnyAsync(t => t.MealTabId == id && t.CoachId == coachId);

    public async Task<bool> OwnsMealAsync(ClaimsPrincipal? user, int id)
        => CoachId(user) is int coachId
           && await _db.Meals.AnyAsync(m => m.MealId == id && m.MealTab.CoachId == coachId);

    public async Task<bool> OwnsProgramAsync(ClaimsPrincipal? user, int id)
        => CoachId(user) is int coachId
           && await _db.ProgramTemplates.AnyAsync(p => p.ProgramTemplateId == id && p.CoachId == coachId);

    /// <summary>Tous ces exercices appartiennent au coach connecté.</summary>
    public async Task<bool> OwnsExercisesAsync(ClaimsPrincipal? user, IEnumerable<int> exerciseTemplateIds)
    {
        if (CoachId(user) is not int coachId) return false;
        var ids = exerciseTemplateIds.Distinct().ToList();
        return await _db.ExerciseTemplates
            .CountAsync(t => t.CoachId == coachId && ids.Contains(t.ExerciseTemplateId)) == ids.Count;
    }
}
