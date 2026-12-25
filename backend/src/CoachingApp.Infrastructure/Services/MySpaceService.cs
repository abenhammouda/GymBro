using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Espace web de l'adhérent (B-012). Il voit ce que son coach en cours a prévu, plus ce qu'il a déjà fait,
/// même avec un ancien coach. Ce qu'un ancien coach avait prévu et qui n'a pas été fait disparaît.
/// </summary>
public class MySpaceService
{
    private const int MessagesPerPage = 50;
    private const string Done = "completed", Planned = "scheduled", Cancelled = "cancelled";

    private readonly CoachingDbContext _db;
    private readonly IMessageService _messages;
    private readonly TimeProvider _clock;

    public MySpaceService(CoachingDbContext db, IMessageService messages, TimeProvider clock)
    {
        _db = db;
        _messages = messages;
        _clock = clock;
    }

    private Task<CoachClient?> OngoingAsync(int adherentId) => _db.CoachClients.AsNoTracking().Include(cc => cc.Coach)
        .FirstOrDefaultAsync(cc => cc.AdherentId == adherentId
            && (cc.Status == CoachClientStatus.Active || cc.Status == CoachClientStatus.Paused));

    public async Task<MyWeekDto> GetWeekAsync(int adherentId, DateTime start)
    {
        start = start.Date;
        var end = start.AddDays(7);
        var relation = await OngoingAsync(adherentId);
        var coachId = relation?.CoachId;

        var sessions = await _db.ScheduledWorkoutSessions.AsNoTracking()
            .Where(s => s.AdherentId == adherentId && s.ScheduledDate >= start && s.ScheduledDate < end
                && s.Status != Cancelled && (s.WorkoutSession.CoachId == coachId || s.Status == Done))
            .Select(s => new
            {
                s.ScheduledWorkoutSessionId, s.ScheduledDate, s.ScheduledTime, s.Status, s.DurationMinutes, s.Effort,
                s.WorkoutSession.Name, s.WorkoutSession.Duration, Exercises = s.WorkoutSession.Exercises.Count
            }).ToListAsync();

        var meals = await _db.ScheduledMeals.AsNoTracking().AsSplitQuery()
            .Include(m => m.Meal).ThenInclude(m => m.Ingredients)
            .Include(m => m.Override!).ThenInclude(o => o.ReplacementMeal!).ThenInclude(m => m.Ingredients)
            .Where(m => m.AdherentId == adherentId && m.ScheduledDate >= start && m.ScheduledDate < end
                && m.Status != Cancelled && (m.Meal.MealTab.CoachId == coachId || m.Status == Done))
            .ToListAsync();

        var plan = relation == null ? null : await _db.MacroPlans.AsNoTracking()
            .Where(p => p.CoachClientId == relation.CoachClientId && p.EndDate == null)
            .OrderByDescending(p => p.StartDate).FirstOrDefaultAsync();

        return new MyWeekDto
        {
            Start = start,
            Coach = ToCoach(relation),
            DailyTarget = plan == null ? null : new MyMacrosDto
            {
                Calories = plan.Calories, Proteins = plan.ProteinGrams, Carbs = plan.CarbsGrams, Fats = plan.FatGrams
            },
            // Tri en mémoire : une semaine tient en quelques lignes.
            Sessions = sessions.OrderBy(s => s.ScheduledDate).ThenBy(s => s.ScheduledTime).Select(s => new MySessionDto
            {
                Id = s.ScheduledWorkoutSessionId,
                Date = s.ScheduledDate,
                Time = Time(s.ScheduledTime),
                Name = s.Name,
                EstimatedMinutes = s.Duration,
                ExerciseCount = s.Exercises,
                Done = s.Status == Done,
                DurationMinutes = s.DurationMinutes,
                Effort = s.Effort
            }).ToList(),
            Meals = meals.OrderBy(m => m.ScheduledDate).ThenBy(m => m.ScheduledTime ?? TimeSpan.MaxValue).Select(ToMeal).ToList()
        };
    }

    /// <summary>null si la séance n'existe pas pour cet adhérent.</summary>
    public async Task<MySessionDetailDto?> GetSessionAsync(int adherentId, int id)
    {
        var s = await _db.ScheduledWorkoutSessions.AsNoTracking().AsSplitQuery()
            .Include(x => x.WorkoutSession).ThenInclude(w => w.Exercises).ThenInclude(e => e.ExerciseTemplate)
            .Include(x => x.SetLogs)
            .FirstOrDefaultAsync(x => x.ScheduledWorkoutSessionId == id && x.AdherentId == adherentId && x.Status != Cancelled);
        if (s == null) return null;
        var canEdit = (await OngoingAsync(adherentId))?.CoachId == s.WorkoutSession.CoachId;
        if (!canEdit && s.Status != Done) return null;

        var exercises = s.WorkoutSession.Exercises.OrderBy(e => e.OrderIndex).ToList();
        var templateIds = exercises.Select(e => e.ExerciseTemplateId).Distinct().ToList();
        var past = await _db.ExerciseSetLogs.AsNoTracking()
            .Where(l => l.ScheduledWorkoutSession.AdherentId == adherentId && l.ScheduledWorkoutSessionId != id
                && l.WeightKg != null && templateIds.Contains(l.ExerciseTemplateId))
            .Select(l => new { l.ExerciseTemplateId, l.WeightKg, l.ScheduledWorkoutSession.CompletedAt })
            .ToListAsync();
        var lastWeights = past.GroupBy(l => l.ExerciseTemplateId).ToDictionary(g => g.Key,
            g => g.GroupBy(l => l.CompletedAt).OrderByDescending(d => d.Key).First().Max(l => l.WeightKg));

        return new MySessionDetailDto
        {
            Id = id,
            Date = s.ScheduledDate,
            Time = Time(s.ScheduledTime),
            Name = s.WorkoutSession.Name,
            Description = s.WorkoutSession.Description,
            EstimatedMinutes = s.WorkoutSession.Duration,
            ExerciseCount = exercises.Count,
            Done = s.Status == Done,
            DurationMinutes = s.DurationMinutes,
            Effort = s.Effort,
            Note = s.AdherentNote,
            CanEdit = canEdit,
            Exercises = exercises.Select(e => new MyExerciseDto
            {
                ExerciseTemplateId = e.ExerciseTemplateId,
                Name = e.ExerciseTemplate.Name,
                Sets = e.Sets,
                Reps = e.Reps,
                RestSeconds = e.RestSeconds,
                Notes = e.Notes,
                Instructions = e.ExerciseTemplate.Instructions,
                VideoUrl = e.ExerciseTemplate.VideoUrl,
                LastWeightKg = lastWeights.GetValueOrDefault(e.ExerciseTemplateId)
            }).ToList(),
            Sets = ToSets(s.SetLogs)
        };
    }

    /// <summary>Enregistre la séance faite. Un second envoi remplace le premier (double clic, correction).</summary>
    public async Task<bool> FinishSessionAsync(int adherentId, int id, FinishSessionRequest request)
    {
        var s = await FindEditableAsync(adherentId, id);
        if (s == null) return false;
        var exercises = await _db.WorkoutSessionExercises.AsNoTracking().Include(e => e.ExerciseTemplate)
            .Where(e => e.WorkoutSessionId == s.WorkoutSessionId).ToListAsync();
        var known = exercises.GroupBy(e => e.ExerciseTemplateId).ToDictionary(g => g.Key, g => g.OrderBy(e => e.OrderIndex).First());

        _db.ExerciseSetLogs.RemoveRange(s.SetLogs);
        foreach (var set in request.Sets.Where(x => known.ContainsKey(x.ExerciseTemplateId)).DistinctBy(x => (x.ExerciseTemplateId, x.SetNumber)))
            _db.ExerciseSetLogs.Add(new ExerciseSetLog
            {
                ScheduledWorkoutSessionId = id,
                ExerciseTemplateId = set.ExerciseTemplateId,
                ExerciseName = Shorten(known[set.ExerciseTemplateId].ExerciseTemplate.Name),
                ExerciseOrder = known[set.ExerciseTemplateId].OrderIndex,
                SetNumber = set.SetNumber,
                WeightKg = set.WeightKg,
                Reps = set.Reps
            });

        var now = _clock.GetUtcNow().UtcDateTime;
        s.Status = Done;
        s.CompletedAt ??= now;
        s.DurationMinutes = request.DurationMinutes;
        s.UpdatedAt = now;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetFeedbackAsync(int adherentId, int id, SessionFeedbackRequest request)
    {
        var s = await FindEditableAsync(adherentId, id);
        if (s is not { Status: Done }) return false;
        s.Effort = request.Effort;
        s.AdherentNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        s.UpdatedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetMealEatenAsync(int adherentId, int id, bool eaten)
    {
        var coachId = (await OngoingAsync(adherentId))?.CoachId;
        var meal = await _db.ScheduledMeals.FirstOrDefaultAsync(m => m.ScheduledMealId == id && m.AdherentId == adherentId
            && m.Status != Cancelled && m.Meal.MealTab.CoachId == coachId);
        if (meal == null) return false;
        meal.Status = eaten ? Done : Planned;
        meal.UpdatedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<MyCoachDto?> GetCoachAsync(int adherentId) => ToCoach(await OngoingAsync(adherentId));

    // ───────────── Messages : toujours avec le coach en cours, jamais un autre ─────────────

    public async Task<MyConversationDto> GetConversationAsync(int adherentId, int? before)
    {
        var relation = await OngoingAsync(adherentId);
        if (relation == null) return new MyConversationDto();
        var id = await ConversationIdAsync(relation);
        var page = await _db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id && (before == null || m.MessageId < before))
            .OrderByDescending(m => m.MessageId).Take(MessagesPerPage + 1).ToListAsync();
        return new MyConversationDto
        {
            Coach = ToCoach(relation),
            HasOlder = page.Count > MessagesPerPage,
            Messages = page.Take(MessagesPerPage).Reverse().Select(MessageResponse.From).ToList()
        };
    }

    /// <summary>La conversation est créée au premier message. null sans suivi en cours.</summary>
    public async Task<MessageResponse?> SendMessageAsync(int adherentId, string text)
    {
        var relation = await OngoingAsync(adherentId);
        if (relation == null) return null;
        var conversation = await _messages.GetOrCreateConversationAsync(relation.CoachId, adherentId);
        return MessageResponse.From(await _messages.SendMessageAsync(adherentId, SenderType.Adherent, conversation.ConversationId, text.Trim()));
    }

    public async Task MarkMessagesAsReadAsync(int adherentId)
    {
        if (await OngoingAsync(adherentId) is { } relation && await ConversationIdAsync(relation) is int id)
            await _messages.MarkConversationAsReadAsync(id, adherentId, SenderType.Adherent);
    }

    /// <summary>Sans les messages d'un ancien coach : l'adhérent ne peut plus les ouvrir ici, le compteur resterait bloqué.</summary>
    public async Task<int> GetUnreadCountAsync(int adherentId)
        => await OngoingAsync(adherentId) is { } relation && await ConversationIdAsync(relation) is int id
            ? (await _messages.GetUnreadByConversationAsync(adherentId, SenderType.Adherent)).GetValueOrDefault(id) : 0;

    private Task<int?> ConversationIdAsync(CoachClient relation) => _db.Conversations.Where(c => c.CoachClientId == relation.CoachClientId)
        .OrderBy(c => c.ConversationId).Select(c => (int?)c.ConversationId).FirstOrDefaultAsync();

    private static MyCoachDto? ToCoach(CoachClient? relation) => relation == null ? null : new MyCoachDto
    {
        Name = relation.Coach.Name,
        Specialization = relation.Coach.Specialization,
        Picture = relation.Coach.ProfilePicture,
        Bio = relation.Coach.Bio,
        Paused = relation.Status == CoachClientStatus.Paused,
        StartDate = relation.StartDate,
        EndDate = relation.EndDate,
        SharedPast = relation.HistorySharedUntil == null ? null : new MySharedPastDto
        {
            Measures = relation.ShareMeasures, Sessions = relation.ShareSessions, Photos = relation.SharePhotos
        }
    };

    private async Task<ScheduledWorkoutSession?> FindEditableAsync(int adherentId, int id)
    {
        var coachId = (await OngoingAsync(adherentId))?.CoachId;
        return await _db.ScheduledWorkoutSessions.Include(s => s.SetLogs)
            .FirstOrDefaultAsync(s => s.ScheduledWorkoutSessionId == id && s.AdherentId == adherentId
                && s.Status != Cancelled && s.WorkoutSession.CoachId == coachId);
    }

    public static List<SetLogDto> ToSets(IEnumerable<ExerciseSetLog> logs) =>
        logs.OrderBy(l => l.ExerciseOrder).ThenBy(l => l.SetNumber).Select(l => new SetLogDto
        {
            ExerciseTemplateId = l.ExerciseTemplateId, ExerciseName = l.ExerciseName, SetNumber = l.SetNumber, WeightKg = l.WeightKg, Reps = l.Reps
        }).ToList();

    private static string Shorten(string name) => name.Length <= 200 ? name : name[..200]; // taille de la colonne

    private static string? Time(TimeSpan? time) => time?.ToString(@"hh\:mm");

    private static MyMealDto ToMeal(ScheduledMeal m)
    {
        var free = m.Override is { ReplacementMeal: null };
        var meal = m.Override?.ReplacementMeal ?? m.Meal;
        var ingredients = free ? [] : meal.Ingredients.OrderBy(i => i.OrderIndex).ToList();
        return new MyMealDto
        {
            Id = m.ScheduledMealId,
            Date = m.ScheduledDate,
            Time = Time(m.ScheduledTime),
            Name = free ? "Repas libre" : meal.Name,
            Description = free ? null : meal.Description,
            Eaten = m.Status == Done,
            FreeMeal = free,
            CoachNote = m.Override?.Notes,
            Ingredients = ingredients.Select(i => new MyIngredientDto { Name = i.Name, Grams = i.QuantityGrams }).ToList(),
            Macros = ingredients.Count == 0 || ingredients.Any(i => i.Calories == null) ? null : new MyMacrosDto
            {
                Calories = ingredients.Sum(i => i.Calories ?? 0),
                Proteins = ingredients.Sum(i => i.Proteins ?? 0),
                Carbs = ingredients.Sum(i => i.Carbs ?? 0),
                Fats = ingredients.Sum(i => i.Fats ?? 0)
            }
        };
    }
}
