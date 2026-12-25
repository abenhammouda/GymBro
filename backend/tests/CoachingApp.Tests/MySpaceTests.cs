using System.Net.Http.Json;
using System.Text.Json;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Tests;

/// <summary>B-012 : espace de l'adhérent, à travers l'API réelle. Le coach 1 suit l'adhérent 2 ; tout est prévu le 4 janvier 2027.</summary>
public class MySpaceTests : IAsyncLifetime
{
    private const string Week = "/api/my/week?start=2027-01-04";
    private ApiTestHost _api = null!;
    public async Task InitializeAsync()
    {
        _api = await ApiTestHost.StartAsync();
        _api.WithDb(db =>
        {
            db.WorkoutSessionExercises.Add(new WorkoutSessionExercise { WorkoutSessionId = _api.Workout, ExerciseTemplateId = _api.Exercise, Sets = 3, Reps = 10, RestSeconds = 90 });
            db.SaveChanges();
        });
    }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<(int Status, JsonElement Json)> Send(Who who, string method, string url, object? body = null)
    {
        var (status, text) = await _api.SendAsync(who, method, url, body == null ? null : JsonContent.Create(body));
        return (status, text.Length == 0 || text[0] is not ('{' or '[') ? default : JsonDocument.Parse(text).RootElement);
    }

    private object Finish(decimal? weight = 60, int? exercise = null) => new
    {
        durationMinutes = 47,
        sets = new[] { new { exerciseTemplateId = exercise ?? _api.Exercise, setNumber = 1, weightKg = weight, reps = 10 } }
    };

    private void EndRelation() => _api.WithDb(db => db.CoachClients.Where(c => c.CoachClientId == _api.Relation)
        .ExecuteUpdate(s => s.SetProperty(c => c.Status, CoachClientStatus.Completed)));

    [Fact]
    public async Task Week_shows_coach_target_sessions_and_meals_of_these_seven_days_only()
    {
        var (status, week) = await Send(Who.Adherent, "GET", Week);
        Assert.Equal(200, status);
        Assert.Equal("Coach 1", week.GetProperty("coach").GetProperty("name").GetString());
        Assert.Equal(2000, week.GetProperty("dailyTarget").GetProperty("calories").GetDecimal());
        Assert.Equal((1, 1), (week.GetProperty("sessions").GetArrayLength(), week.GetProperty("meals").GetArrayLength()));

        foreach (var other in new[] { "2026-12-28", "2027-01-05" })
        {
            var next = (await Send(Who.Adherent, "GET", $"/api/my/week?start={other}")).Json;
            Assert.Equal((0, 0), (next.GetProperty("sessions").GetArrayLength(), next.GetProperty("meals").GetArrayLength()));
        }
        Assert.Equal(400, (await Send(Who.Adherent, "GET", "/api/my/week")).Status);
    }

    [Fact]
    public async Task Space_is_for_signed_in_adherents_only()
    {
        Assert.Equal(401, (await Send(Who.Anonymous, "GET", Week)).Status);
        Assert.Equal(403, (await Send(Who.Coach, "GET", Week)).Status);
        var other = (await Send(Who.OtherAdherent, "GET", Week)).Json;
        Assert.Equal(0, other.GetProperty("sessions").GetArrayLength());
    }

    [Fact]
    public async Task Finished_session_is_saved_and_seen_by_the_coach()
    {
        Assert.Equal(204, (await Send(Who.Adherent, "POST", $"/api/my/sessions/{_api.ScheduledWorkout}/finish", Finish())).Status);
        Assert.Equal(204, (await Send(Who.Adherent, "PUT", $"/api/my/sessions/{_api.ScheduledWorkout}/feedback", new { effort = "Hard", note = "Épaule sensible" })).Status);

        var seen = (await Send(Who.Coach, "GET", $"/api/scheduledworkoutsessions/{_api.ScheduledWorkout}")).Json;
        Assert.Equal(("completed", 47, "Hard", "Épaule sensible"), (seen.GetProperty("status").GetString(),
            seen.GetProperty("durationMinutes").GetInt32(), seen.GetProperty("effort").GetString(), seen.GetProperty("adherentNote").GetString()));
        var set = Assert.Single(seen.GetProperty("sets").EnumerateArray());
        Assert.Equal(("Squat", 60m, 10), (set.GetProperty("exerciseName").GetString(), set.GetProperty("weightKg").GetDecimal(), set.GetProperty("reps").GetInt32()));
    }

    [Fact]
    public async Task Sending_a_session_twice_replaces_it_and_unknown_exercises_are_ignored()
    {
        var url = $"/api/my/sessions/{_api.ScheduledWorkout}/finish";
        await Send(Who.Adherent, "POST", url, Finish(60));
        await Send(Who.Adherent, "POST", url, Finish(65));
        _api.WithDb(db => Assert.Equal(65, Assert.Single(db.ExerciseSetLogs.ToList()).WeightKg));
        await Send(Who.Adherent, "POST", url, Finish(65, _api.OtherExercise));
        _api.WithDb(db => Assert.Empty(db.ExerciseSetLogs.ToList()));
    }

    [Fact]
    public async Task Next_session_recalls_the_heaviest_weight_of_the_last_one()
    {
        var next = 0;
        _api.WithDb(db =>
        {
            void Past(int days, params decimal[] weights) => db.ScheduledWorkoutSessions.Add(new ScheduledWorkoutSession
            {
                WorkoutSessionId = _api.Workout, AdherentId = ApiTestHost.AdherentId, ScheduledDate = ApiTestHost.PlannedOn, Status = "completed",
                CompletedAt = DateTime.UtcNow.AddDays(-days),
                SetLogs = weights.Select((w, i) => new ExerciseSetLog { ExerciseTemplateId = _api.Exercise, ExerciseName = "Squat", SetNumber = i + 1, WeightKg = w, Reps = 8 }).ToList()
            });
            Past(20, 90);
            Past(3, 70, 72.5m, 60);
            var planned = new ScheduledWorkoutSession { WorkoutSessionId = _api.Workout, AdherentId = ApiTestHost.AdherentId, ScheduledDate = ApiTestHost.PlannedOn };
            db.Add(planned);
            db.SaveChanges();
            next = planned.ScheduledWorkoutSessionId;
        });
        var exercise = (await Send(Who.Adherent, "GET", $"/api/my/sessions/{next}")).Json.GetProperty("exercises")[0];
        Assert.Equal(72.5m, exercise.GetProperty("lastWeightKg").GetDecimal());
    }

    [Theory]
    [InlineData("""{"durationMinutes":-1,"sets":[]}""")]
    [InlineData("""{"durationMinutes":5,"sets":[{"exerciseTemplateId":1,"setNumber":1,"weightKg":5000}]}""")]
    public async Task Absurd_values_are_refused(string json) => Assert.Equal(400,
        (await Send(Who.Adherent, "POST", $"/api/my/sessions/{_api.ScheduledWorkout}/finish", JsonDocument.Parse(json).RootElement)).Status);

    [Fact]
    public async Task Feedback_needs_a_finished_session_and_a_known_effort()
    {
        var url = $"/api/my/sessions/{_api.ScheduledWorkout}/feedback";
        Assert.Equal(404, (await Send(Who.Adherent, "PUT", url, new { effort = "Ok" })).Status);
        await Send(Who.Adherent, "POST", $"/api/my/sessions/{_api.ScheduledWorkout}/finish", Finish());
        Assert.Equal(400, (await Send(Who.Adherent, "PUT", url, new { effort = "Énorme" })).Status);
    }

    [Fact]
    public async Task Meal_can_be_checked_and_unchecked()
    {
        async Task<bool> Eaten() => (await Send(Who.Adherent, "GET", Week)).Json.GetProperty("meals")[0].GetProperty("eaten").GetBoolean();
        var url = $"/api/my/meals/{_api.ScheduledMeal}/eaten";
        Assert.False(await Eaten());
        Assert.Equal(204, (await Send(Who.Adherent, "PUT", url, new { eaten = true })).Status);
        Assert.True(await Eaten());
        await Send(Who.Adherent, "PUT", url, new { eaten = false });
        Assert.False(await Eaten());
    }

    [Fact]
    public async Task Replaced_meal_shows_the_replacement_and_free_meal_shows_no_food()
    {
        async Task<JsonElement> Meal() => (await Send(Who.Adherent, "GET", Week)).Json.GetProperty("meals")[0];

        Assert.True((await Meal()).GetProperty("freeMeal").GetBoolean()); // la base de test contient un repas libre
        Assert.Equal("Repas libre", (await Meal()).GetProperty("name").GetString());

        _api.WithDb(db => { db.Set<MealOverride>().Single().ReplacementMealId = _api.UnplannedMeal; db.SaveChanges(); });
        Assert.Equal("Libre", (await Meal()).GetProperty("name").GetString());

        _api.WithDb(db => db.Set<MealOverride>().ExecuteDelete());
        var normal = await Meal();
        Assert.Equal(("Déjeuner", 130m), (normal.GetProperty("name").GetString(), normal.GetProperty("macros").GetProperty("calories").GetDecimal()));
    }

    [Fact]
    public async Task After_the_end_only_what_was_done_remains_and_nothing_can_change()
    {
        await Send(Who.Adherent, "POST", $"/api/my/sessions/{_api.ScheduledWorkout}/finish", Finish());
        EndRelation();

        var week = (await Send(Who.Adherent, "GET", Week)).Json;
        Assert.Equal(JsonValueKind.Null, week.GetProperty("coach").ValueKind);
        Assert.Equal(JsonValueKind.Null, week.GetProperty("dailyTarget").ValueKind);
        Assert.Equal((1, 0), (week.GetProperty("sessions").GetArrayLength(), week.GetProperty("meals").GetArrayLength()));

        var session = await Send(Who.Adherent, "GET", $"/api/my/sessions/{_api.ScheduledWorkout}");
        Assert.Equal((200, false), (session.Status, session.Json.GetProperty("canEdit").GetBoolean()));
        Assert.Equal(404, (await Send(Who.Adherent, "POST", $"/api/my/sessions/{_api.ScheduledWorkout}/finish", Finish())).Status);
        Assert.Equal(404, (await Send(Who.Adherent, "PUT", $"/api/my/meals/{_api.ScheduledMeal}/eaten", new { eaten = true })).Status);
    }

    [Fact]
    public async Task Session_planned_by_a_former_coach_is_gone()
    {
        EndRelation();
        Assert.Equal(404, (await Send(Who.Adherent, "GET", $"/api/my/sessions/{_api.ScheduledWorkout}")).Status);
    }

    private Task<(int Status, JsonElement Json)> Write(string text) => Send(Who.Adherent, "POST", "/api/my/messages", new { text });
    private async Task<int> Unread() => (await Send(Who.Adherent, "GET", "/api/my/messages/unread-count")).Json.GetProperty("count").GetInt32();
    private static string[] Texts(JsonElement conversation) =>
        conversation.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("messageText").GetString()!).ToArray();

    [Fact]
    public async Task Adherent_and_coach_write_to_each_other()
    {
        Assert.Equal(1, await Unread()); // « Bonjour » du coach
        Assert.Equal(204, (await Send(Who.Adherent, "PUT", "/api/my/messages/read")).Status);
        Assert.Equal(0, await Unread());

        var sent = await Write("  Salut coach  ");
        Assert.Equal((200, "Salut coach", "Adherent"), (sent.Status, sent.Json.GetProperty("messageText").GetString(), sent.Json.GetProperty("senderType").GetString()));
        Assert.Equal(0, await Unread()); // ses propres messages ne comptent pas

        var conversation = (await Send(Who.Adherent, "GET", "/api/my/messages")).Json;
        Assert.Equal(["Bonjour", "Salut coach"], Texts(conversation));
        Assert.Equal("Coach 1", conversation.GetProperty("coach").GetProperty("name").GetString());
        // Heure annoncée en UTC : le navigateur l'affiche dans le fuseau de l'adhérent.
        Assert.All(conversation.GetProperty("messages").EnumerateArray(), m => Assert.EndsWith("Z", m.GetProperty("sentAt").GetString()));

        await Write("Tu es là ?");
        var list = Assert.Single((await Send(Who.Coach, "GET", "/api/messages/conversations")).Json.EnumerateArray());
        Assert.Equal((2, true, "Tu es là ?"), (list.GetProperty("unreadCount").GetInt32(), list.GetProperty("canWrite").GetBoolean(),
            list.GetProperty("lastMessage").GetProperty("messageText").GetString()));
    }

    [Theory, InlineData(""), InlineData("   "), InlineData(null)]
    public async Task Empty_message_is_refused(string? text) => Assert.Equal(400, (await Write(text!)).Status);

    [Fact]
    public async Task Too_long_message_is_refused()
    {
        Assert.Equal(200, (await Write(new string('a', 5000))).Status);
        Assert.Equal(400, (await Write(new string('a', 5001))).Status);
    }

    [Fact]
    public async Task First_message_creates_the_conversation_and_no_one_else_sees_it()
    {
        // L'adhérent 1, suivi par le coach 2, n'a encore aucune conversation.
        Assert.Empty(Texts((await Send(Who.OtherAdherent, "GET", "/api/my/messages")).Json));
        for (var i = 0; i < 2; i++)
            Assert.Equal(200, (await Send(Who.OtherAdherent, "POST", "/api/my/messages", new { text = "Privé" })).Status);

        Assert.Equal(["Bonjour"], Texts((await Send(Who.Adherent, "GET", "/api/my/messages")).Json));
        Assert.Equal(["Privé", "Privé"], Texts((await Send(Who.OtherAdherent, "GET", "/api/my/messages")).Json));
        _api.WithDb(db => Assert.Equal(2, db.Conversations.Count()));
    }

    [Fact]
    public async Task Long_conversation_is_read_page_by_page()
    {
        _api.WithDb(db =>
        {
            for (var i = 2; i <= 101; i++) // avec « Bonjour » : 101 messages, soit 50 + 50 + 1
                db.Messages.Add(new Message { ConversationId = _api.Conversation, SenderId = 1, SenderType = SenderType.Coach, MessageText = $"m{i}" });
            db.SaveChanges();
        });
        var (url, seen) = ("/api/my/messages", new List<string>());
        foreach (var (count, older) in new[] { (50, true), (50, true), (1, false) })
        {
            var page = (await Send(Who.Adherent, "GET", url)).Json;
            Assert.Equal((count, older), (Texts(page).Length, page.GetProperty("hasOlder").GetBoolean()));
            seen.InsertRange(0, Texts(page));
            url = $"/api/my/messages?before={page.GetProperty("messages")[0].GetProperty("messageId").GetInt32()}";
        }
        Assert.Equal(["Bonjour", .. Enumerable.Range(2, 100).Select(i => $"m{i}")], seen);
    }

    [Fact]
    public async Task After_the_end_neither_side_can_write_any_more()
    {
        EndRelation();
        Assert.Equal(409, (await Write("Encore là ?")).Status);
        Assert.Equal(0, await Unread()); // pas de compteur impossible à vider
        Assert.Equal(204, (await Send(Who.Adherent, "PUT", "/api/my/messages/read")).Status);
        var mine = (await Send(Who.Adherent, "GET", "/api/my/messages")).Json;
        Assert.Equal((JsonValueKind.Null, 0), (mine.GetProperty("coach").ValueKind, Texts(mine).Length));

        // L'ancienne route, celle du mobile et du coach, applique la même règle.
        foreach (var who in new[] { Who.Coach, Who.Adherent })
            Assert.Equal(403, (await Send(who, "POST", "/api/messages", new { conversationId = _api.Conversation, messageText = "Hé" })).Status);
        Assert.False((await Send(Who.Coach, "GET", "/api/messages/conversations")).Json[0].GetProperty("canWrite").GetBoolean());
        _api.WithDb(db => Assert.Equal(1, db.Messages.Count()));
    }

    [Fact]
    public async Task A_paused_adherent_can_still_write()
    {
        _api.WithDb(db => db.CoachClients.Where(c => c.CoachClientId == _api.Relation).ExecuteUpdate(s => s.SetProperty(c => c.Status, CoachClientStatus.Paused)));
        Assert.Equal(200, (await Write("Je reprends lundi")).Status);
    }

    [Fact]
    public async Task Messages_go_to_the_new_coach_after_a_change()
    {
        EndRelation();
        _api.WithDb(db =>
        {
            db.CoachClients.Add(new CoachClient { CoachId = ApiTestHost.OtherCoachId, AdherentId = ApiTestHost.AdherentId, StartDate = DateTime.UtcNow, HistorySharedUntil = DateTime.UtcNow, ShareSessions = true });
            db.SaveChanges();
        });
        Assert.Equal(200, (await Write("Bonjour nouveau coach")).Status);
        Assert.Equal(["Bonjour nouveau coach"], Texts((await Send(Who.Adherent, "GET", "/api/my/messages")).Json));
        Assert.Single((await Send(Who.OtherCoach, "GET", "/api/messages/conversations")).Json.EnumerateArray());
        _api.WithDb(db => Assert.Equal(1, db.Messages.Count(m => m.ConversationId == _api.Conversation)));

        var coach = (await Send(Who.Adherent, "GET", "/api/my/coach")).Json;
        var shared = coach.GetProperty("sharedPast");
        Assert.Equal(("Coach 2", false, true, false), (coach.GetProperty("name").GetString(), shared.GetProperty("measures").GetBoolean(),
            shared.GetProperty("sessions").GetBoolean(), shared.GetProperty("photos").GetBoolean()));
    }

    [Fact]
    public async Task Coach_page_shows_the_current_coach_only()
    {
        var coach = await Send(Who.Adherent, "GET", "/api/my/coach");
        Assert.Equal((200, "Coach 1", JsonValueKind.Null), (coach.Status, coach.Json.GetProperty("name").GetString(), coach.Json.GetProperty("sharedPast").ValueKind));
        EndRelation();
        Assert.Equal(204, (await Send(Who.Adherent, "GET", "/api/my/coach")).Status);
    }

    [Theory, InlineData("GET", "messages"), InlineData("POST", "messages"), InlineData("PUT", "messages/read"), InlineData("GET", "messages/unread-count"), InlineData("GET", "coach")]
    public async Task Messages_and_coach_are_for_signed_in_adherents_only(string method, string path)
    {
        Assert.Equal(401, (await Send(Who.Anonymous, method, "/api/my/" + path, method == "POST" ? new { text = "x" } : null)).Status);
        Assert.Equal(403, (await Send(Who.Coach, method, "/api/my/" + path, method == "POST" ? new { text = "x" } : null)).Status);
    }
}
