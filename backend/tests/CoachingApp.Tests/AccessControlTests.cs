using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CoachingApp.API.Controllers;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Tests;

/// <summary>B-010 : chaque route n'est ouverte qu'au coach et à l'adhérent concernés.</summary>
public class AccessControlTests
{
    /// <param name="Url">Adresse avec ses numéros, à partir du jeu d'essai.</param>
    /// <param name="AdherentToo">L'adhérent concerné y a droit (sinon : son coach seulement).</param>
    /// <param name="CoachToo">Le coach concerné y a droit (sinon : l'adhérent seulement).</param>
    /// <param name="Success">Réponse attendue pour une personne concernée ; 0 = n'importe quel 2xx.</param>
    private record Route(Func<ApiTestHost, string> Url, Func<ApiTestHost, HttpContent?>? Body = null,
        bool AdherentToo = false, bool CoachToo = true, int Success = 0);

    private static HttpContent Json(object o) => new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");

    private static HttpContent Form(params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        return form;
    }

    private static HttpContent WorkoutForm(int exerciseId) => Form(("name", "S"), ("category", "LowerBody"), ("status", "Active"),
        ("exercises", $"[{{\"exerciseTemplateId\":{exerciseId},\"sets\":3,\"reps\":10}}]"));

    private static HttpContent MealForm(int tabId) => Form(("mealData",
        JsonSerializer.Serialize(new { mealTabId = tabId, name = "R", ingredients = Array.Empty<object>(), orderIndex = 0 })));

    private const string Date = "2027-02-01";

    // Clé : « contrôleur.méthode », comparée à la liste réelle des routes de l'API par Every_route_is_covered.
    private static readonly Dictionary<string, Route> Routes = new()
    {
        ["CoachClients.GetClientProfile"] = new(h => $"GET /api/coachclients/{h.Relation}/profile"),
        ["CoachClients.UpdateClientStatus"] = new(h => $"PATCH /api/coachclients/{h.Relation}/status", _ => Json(new { status = "Paused" })),

        ["MacroPlans.GetCurrentPlan"] = new(h => $"GET /api/macroplans/{h.Relation}/current", AdherentToo: true),
        ["MacroPlans.GetHistory"] = new(h => $"GET /api/macroplans/{h.Relation}/history", AdherentToo: true),
        ["MacroPlans.CreatePlan"] = new(_ => "POST /api/macroplans", h => Json(new { coachClientId = h.Relation, calories = 2100 })),

        ["WeeklyProgress.GetProgress"] = new(h => $"GET /api/weeklyprogress/{h.Relation}", AdherentToo: true),
        ["WeeklyProgress.SubmitProgress"] = new(_ => "POST /api/weeklyprogress",
            h => Json(new { coachClientId = h.Relation, weekNumber = 1, currentWeight = 80 }), AdherentToo: true, CoachToo: false),

        ["Messages.GetMessages"] = new(h => $"GET /api/messages/conversation/{h.Conversation}", AdherentToo: true),
        ["Messages.SendMessage"] = new(_ => "POST /api/messages",
            h => Json(new { conversationId = h.Conversation, messageText = "Salut" }), AdherentToo: true),
        ["Messages.MarkAsRead"] = new(h => $"PUT /api/messages/{h.Message}/read", AdherentToo: true),
        ["Messages.MarkConversationAsRead"] = new(h => $"PUT /api/messages/conversation/{h.Conversation}/read", AdherentToo: true),
        ["Messages.GetOrCreateConversation"] = new(_ => "POST /api/messages/conversation",
            _ => Json(new { coachId = ApiTestHost.CoachId, adherentId = ApiTestHost.AdherentId }), AdherentToo: true),

        ["ScheduledWorkoutSessions.GetClientScheduledSessions"] = new(_ => $"GET /api/scheduledworkoutsessions/client/{ApiTestHost.AdherentId}", AdherentToo: true),
        ["ScheduledWorkoutSessions.GetScheduledSession"] = new(h => $"GET /api/scheduledworkoutsessions/{h.ScheduledWorkout}", AdherentToo: true),
        ["ScheduledWorkoutSessions.CreateScheduledSession"] = new(_ => "POST /api/scheduledworkoutsessions",
            h => Json(new { workoutSessionId = h.Workout, adherentId = ApiTestHost.AdherentId, scheduledDate = Date })),
        ["ScheduledWorkoutSessions.BulkScheduleSessions"] = new(_ => "POST /api/scheduledworkoutsessions/bulk-schedule",
            h => Json(new { workoutSessionId = h.Workout, adherentId = ApiTestHost.AdherentId, startDate = Date, sessionsPerWeek = 2 })),
        ["ScheduledWorkoutSessions.UpdateScheduledSession"] = new(h => $"PUT /api/scheduledworkoutsessions/{h.ScheduledWorkout}",
            _ => Json(new { scheduledDate = Date, status = "completed" }), AdherentToo: true),
        ["ScheduledWorkoutSessions.DeleteScheduledSession"] = new(h => $"DELETE /api/scheduledworkoutsessions/{h.ScheduledWorkout}"),

        ["ScheduledMeals.GetClientScheduledMeals"] = new(_ => $"GET /api/scheduledmeals/client/{ApiTestHost.AdherentId}", AdherentToo: true),
        ["ScheduledMeals.GetScheduledMeal"] = new(h => $"GET /api/scheduledmeals/{h.ScheduledMeal}", AdherentToo: true),
        ["ScheduledMeals.CreateScheduledMeal"] = new(_ => "POST /api/scheduledmeals",
            h => Json(new { mealId = h.Meal, adherentId = ApiTestHost.AdherentId, scheduledDate = Date })),
        ["ScheduledMeals.UpdateScheduledMeal"] = new(h => $"PUT /api/scheduledmeals/{h.ScheduledMeal}",
            _ => Json(new { scheduledDate = Date, status = "completed" }), AdherentToo: true),
        ["ScheduledMeals.DeleteScheduledMeal"] = new(h => $"DELETE /api/scheduledmeals/{h.ScheduledMeal}"),
        ["ScheduledMeals.CreateOverride"] = new(h => $"POST /api/scheduledmeals/{h.ScheduledMeal}/override",
            h => Json(new { actionType = "Replace", replacementMealId = h.Meal })),
        ["ScheduledMeals.DeleteOverride"] = new(h => $"DELETE /api/scheduledmeals/{h.ScheduledMeal}/override"),

        ["MySpace.GetSession"] = new(h => $"GET /api/my/sessions/{h.ScheduledWorkout}", AdherentToo: true, CoachToo: false),
        ["MySpace.FinishSession"] = new(h => $"POST /api/my/sessions/{h.ScheduledWorkout}/finish",
            _ => Json(new { durationMinutes = 40 }), AdherentToo: true, CoachToo: false),
        // 404 : la séance de test n'est pas terminée ; le cas normal est dans MySpaceTests.
        ["MySpace.SetFeedback"] = new(h => $"PUT /api/my/sessions/{h.ScheduledWorkout}/feedback",
            _ => Json(new { effort = "Ok" }), AdherentToo: true, CoachToo: false, Success: 404),
        ["MySpace.SetMealEaten"] = new(h => $"PUT /api/my/meals/{h.ScheduledMeal}/eaten",
            _ => Json(new { eaten = true }), AdherentToo: true, CoachToo: false),

        ["Programs.GetProgram"] = new(h => $"GET /api/programs/{h.Program}"),
        ["Programs.UpdateProgram"] = new(h => $"PUT /api/programs/{h.Program}", _ => Form(("Name", "P"), ("Status", "Draft"), ("Duration", "4"))),
        ["Programs.DeleteProgram"] = new(h => $"DELETE /api/programs/{h.Program}"),

        ["ExerciseTemplates.GetExerciseTemplate"] = new(h => $"GET /api/exercisetemplates/{h.Exercise}"),
        ["ExerciseTemplates.UpdateExerciseTemplate"] = new(h => $"PUT /api/exercisetemplates/{h.Exercise}", _ => Form(("Name", "E"), ("Category", "Jambes"))),
        ["ExerciseTemplates.DeleteExerciseTemplate"] = new(h => $"DELETE /api/exercisetemplates/{h.Exercise}"),

        ["WorkoutSessions.GetWorkoutSession"] = new(h => $"GET /api/workoutsessions/{h.Workout}"),
        ["WorkoutSessions.UpdateWorkoutSession"] = new(h => $"PUT /api/workoutsessions/{h.Workout}", h => WorkoutForm(h.Exercise)),
        // 409 : la séance a un client affecté, la règle métier est donc bien atteinte.
        ["WorkoutSessions.DeleteWorkoutSession"] = new(h => $"DELETE /api/workoutsessions/{h.Workout}", Success: 409),
        ["WorkoutSessions.SetStatus"] = new(h => $"PATCH /api/workoutsessions/{h.Workout}/status", _ => Json(new { status = "Active" })),
        ["WorkoutSessions.GetDuplicateDraft"] = new(h => $"POST /api/workoutsessions/{h.Workout}/duplicate-draft"),
        ["WorkoutSessions.GetAssignedClients"] = new(h => $"GET /api/workoutsessions/{h.Workout}/clients"),
        ["WorkoutSessions.AssignClients"] = new(h => $"POST /api/workoutsessions/{h.Workout}/clients",
            _ => Json(new { adherentIds = new[] { ApiTestHost.AdherentId } })),
        ["WorkoutSessions.UnassignClient"] = new(h => $"DELETE /api/workoutsessions/{h.Workout}/clients/{ApiTestHost.AdherentId}"),

        ["Meals.GetMeals"] = new(h => $"GET /api/meals?tabId={h.Tab}"),
        ["Meals.CreateMeal"] = new(_ => "POST /api/meals", h => MealForm(h.Tab)),
        ["Meals.UpdateMeal"] = new(h => $"PUT /api/meals/{h.Meal}", h => MealForm(h.Tab)),
        ["Meals.DeleteMeal"] = new(h => $"DELETE /api/meals/{h.UnplannedMeal}"),
        ["Meals.CalculateMacros"] = new(h => $"POST /api/meals/{h.Meal}/calculate-macros"),
        ["Meals.SetIngredientMacros"] = new(h => $"PUT /api/meals/{h.Meal}/ingredients/{h.Ingredient}/macros", _ => Json(new { calories = 1 })),
        ["MealTabs.DeleteMealTab"] = new(h => $"DELETE /api/meals/tabs/{h.OtherTab}", Success: 404), // onglet d'un autre coach
    };

    /// <summary>Réservées aux coachs ; l'identité vient du token, il n'y a pas de numéro à vérifier.</summary>
    private static readonly Dictionary<string, string> CoachOnly = new()
    {
        ["Invitations.Create"] = "POST /api/invitations",
        ["Invitations.GetMine"] = "GET /api/invitations",
        ["Invitations.Cancel"] = "DELETE /api/invitations/1",
        ["CoachClients.GetMyClients"] = "GET /api/coachclients/my-clients",
        ["ScheduledWorkoutSessions.GetCoachScheduledSessions"] = "GET /api/scheduledworkoutsessions/coach",
        ["ScheduledMeals.GetCoachScheduledMeals"] = "GET /api/scheduledmeals/coach",
        ["Programs.GetPrograms"] = "GET /api/programs",
        ["Programs.CreateProgram"] = "POST /api/programs",
        ["ExerciseTemplates.GetExerciseTemplates"] = "GET /api/exercisetemplates",
        ["ExerciseTemplates.CreateExerciseTemplate"] = "POST /api/exercisetemplates",
        ["ExerciseTemplates.ImportVideo"] = "POST /api/exercisetemplates/import-video",
        ["ExerciseTemplates.ListChannelVideos"] = "POST /api/exercisetemplates/list-channel",
        ["WorkoutSessions.GetWorkoutSessions"] = "GET /api/workoutsessions",
        ["WorkoutSessions.CreateWorkoutSession"] = "POST /api/workoutsessions",
        ["Meals.CheckIngredients"] = "POST /api/meals/check-ingredients",
        ["MealTabs.GetMealTabs"] = "GET /api/meals/tabs",
        ["MealTabs.CreateMealTab"] = "POST /api/meals/tabs",
        ["MuscleGroupImages.FetchImages"] = "POST /api/musclegroupimages/fetch",
        ["AiUsage.GetMyUsage"] = "GET /api/ai-usage/me",
        ["SupplementSets.GetAll"] = "GET /api/supplement-sets",
        ["SupplementSets.AddNext"] = "POST /api/supplement-sets/next?kind=x",
        ["SupplementSets.Delete"] = "DELETE /api/supplement-sets/1",
        ["SupplementSets.AddGroup"] = "POST /api/supplement-sets/1/groups",
        ["SupplementSets.RenameGroup"] = "PUT /api/supplement-sets/1/groups/1",
        ["SupplementSets.DeleteGroup"] = "DELETE /api/supplement-sets/1/groups/1",
        ["SupplementSets.UpdateGroupItems"] = "PUT /api/supplement-sets/1/groups/1/items",
    };

    /// <summary>Tout utilisateur connecté : données de l'appelant seulement, ou images communes.</summary>
    private static readonly Dictionary<string, string> SignedIn = new()
    {
        ["CoachClients.GetCoachClients"] = "GET /api/coachclients",
        ["Messages.GetConversations"] = "GET /api/messages/conversations",
        ["Messages.GetUnreadCount"] = "GET /api/messages/unread-count",
        ["MuscleGroupImages.GetAllImages"] = "GET /api/musclegroupimages",
        ["MuscleGroupImages.GetImagesByCategory"] = "GET /api/musclegroupimages/category/x",
    };

    /// <summary>Protégées par le secret du lien, testées dans InvitationTests ; accepter demande un compte adhérent.</summary>
    private static readonly string[] ByInvitationLink = ["Invitations.GetByToken", "Invitations.Decline", "Invitations.Accept"];

    /// <summary>Sans numéro dans l'adresse : l'adhérent n'y voit que lui. Testée dans MySpaceTests.</summary>
    private static readonly string[] OwnSpace = ["MySpace.GetWeek", "MySpace.GetCoach", "MySpace.GetMessages",
        "MySpace.SendMessage", "MySpace.MarkMessagesAsRead", "MySpace.GetUnreadCount"];

    public static TheoryData<string> RouteNames => new(Routes.Keys);

    private static async Task<int> Call(ApiTestHost h, Who who, Route r)
    {
        var parts = r.Url(h).Split(' ');
        return (await h.SendAsync(who, parts[0], parts[1], r.Body?.Invoke(h))).Status;
    }

    [Theory, MemberData(nameof(RouteNames))]
    public async Task Only_the_people_concerned_get_in(string name)
    {
        var r = Routes[name];
        await using var h = await ApiTestHost.StartAsync();

        // Les refus d'abord : la donnée existe encore, un 404 vient donc bien du contrôle d'accès.
        Assert.Equal(401, await Call(h, Who.Anonymous, r));
        foreach (var outsider in new[] { Who.OtherCoach, Who.OtherAdherent })
        {
            if (name == "MealTabs.DeleteMealTab" && outsider == Who.OtherCoach) continue; // propriétaire de l'onglet visé
            Assert.True(await Call(h, outsider, r) is 403 or 404, $"{name} ouverte à {outsider}");
        }
        if (!r.AdherentToo) Assert.Equal(403, await Call(h, Who.Adherent, r));
        if (!r.CoachToo) Assert.Equal(403, await Call(h, Who.Coach, r));

        // Puis les personnes concernées.
        foreach (var who in new[] { Who.Adherent, Who.Coach })
        {
            if (who == Who.Adherent ? !r.AdherentToo : !r.CoachToo) continue;
            var status = await Call(h, who, r);
            Assert.True(r.Success == 0 ? status is >= 200 and < 300 : status == r.Success, $"{name} : {status} pour {who}");
        }
    }

    [Fact]
    public async Task Coach_routes_refuse_adherents_and_every_route_refuses_anonymous()
    {
        await using var h = await ApiTestHost.StartAsync();
        foreach (var (name, route) in CoachOnly.Concat(SignedIn))
        {
            var p = route.Split(' ');
            Assert.True((await h.SendAsync(Who.Anonymous, p[0], p[1])).Status == 401, $"{name} ouverte sans connexion");
            var status = (await h.SendAsync(Who.OtherAdherent, p[0], p[1])).Status;
            Assert.True(CoachOnly.ContainsKey(name) ? status == 403 : status == 200, $"{name} : {status} pour un adhérent");
        }
    }

    /// <summary>Une nouvelle route doit être classée ici, donc testée, sinon ce test échoue.</summary>
    [Fact]
    public void Every_route_is_covered()
    {
        var actual = typeof(MealsController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .Where(t => t != typeof(AuthController)       // connexion : ouverte par nature
                     && t != typeof(FoodCheckController)) // 404 hors développement, voir plus bas
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Select(m => $"{t.Name[..^"Controller".Length]}.{m.Name}"));
        Assert.Equal(Routes.Keys.Concat(CoachOnly.Keys).Concat(SignedIn.Keys).Concat(ByInvitationLink).Concat(OwnSpace).Order(), actual.Order());
    }

    [Fact]
    public async Task Relations_list_contains_only_the_callers()
    {
        await using var h = await ApiTestHost.StartAsync();
        foreach (var (who, mine) in new[] { (Who.Coach, true), (Who.Adherent, true), (Who.OtherCoach, false), (Who.OtherAdherent, false) })
        {
            using var doc = JsonDocument.Parse((await h.SendAsync(who, "GET", "/api/coachclients")).Body);
            var only = Assert.Single(doc.RootElement.EnumerateArray());
            Assert.Equal(mine, only.GetProperty("coachClientId").GetInt32() == h.Relation);
        }
    }

    /// <summary>Un adhérent suivi par deux coachs : chacun ne voit que ce qu'il a planifié, l'adhérent voit tout.</summary>
    [Theory, InlineData("scheduledmeals"), InlineData("scheduledworkoutsessions")]
    public async Task Each_coach_sees_only_what_they_planned(string route)
    {
        await using var h = await ApiTestHost.StartAsync();
        h.WithDb(db =>
        {
            // Un seul coach en cours à la fois : la relation avec l'autre coach est terminée.
            db.CoachClients.Add(new CoachClient { CoachId = ApiTestHost.OtherCoachId, AdherentId = ApiTestHost.AdherentId, StartDate = DateTime.UtcNow, Status = CoachClientStatus.Inactive });
            db.ScheduledMeals.Add(new ScheduledMeal { MealId = h.OtherMeal, AdherentId = ApiTestHost.AdherentId, ScheduledDate = ApiTestHost.PlannedOn });
            db.ScheduledWorkoutSessions.Add(new ScheduledWorkoutSession
            {
                WorkoutSession = new WorkoutSession { CoachId = ApiTestHost.OtherCoachId, Name = "Autre", Category = "Core" },
                AdherentId = ApiTestHost.AdherentId,
                ScheduledDate = ApiTestHost.PlannedOn
            });
            db.SaveChanges();
        });

        foreach (var (who, count) in new[] { (Who.Coach, 1), (Who.OtherCoach, 1), (Who.Adherent, 2) })
        {
            using var doc = JsonDocument.Parse((await h.SendAsync(who, "GET", $"/api/{route}/client/{ApiTestHost.AdherentId}")).Body);
            Assert.Equal(count, doc.RootElement.GetArrayLength());
        }
    }

    [Fact]
    public async Task Adherent_ticks_what_is_done_but_cannot_move_it()
    {
        await using var h = await ApiTestHost.StartAsync();
        // Corps envoyé par l'app mobile : le statut seul, sans date.
        Assert.Equal(200, (await h.SendAsync(Who.Adherent, "PUT", $"/api/scheduledworkoutsessions/{h.ScheduledWorkout}", Json(new { status = "completed" }))).Status);
        Assert.Equal(200, (await h.SendAsync(Who.Adherent, "PUT", $"/api/scheduledmeals/{h.ScheduledMeal}", Json(new { status = "completed", scheduledDate = Date }))).Status);
        h.WithDb(db =>
        {
            var (w, m) = (db.ScheduledWorkoutSessions.Single(), db.ScheduledMeals.Single());
            Assert.Equal(("completed", ApiTestHost.PlannedOn), (w.Status, w.ScheduledDate));
            Assert.Equal(("completed", ApiTestHost.PlannedOn), (m.Status, m.ScheduledDate));
        });
    }

    /// <summary>Un coach ne peut pas glisser le numéro d'un autre dans une route qui, elle, lui appartient.</summary>
    [Fact]
    public async Task Coach_cannot_borrow_foreign_ids_in_the_body()
    {
        await using var h = await ApiTestHost.StartAsync();
        const int stranger = ApiTestHost.OtherAdherentId;
        var calls = new (string Method, string Url, HttpContent Body)[]
        {
            ("POST", "/api/scheduledworkoutsessions", Json(new { workoutSessionId = h.Workout, adherentId = stranger, scheduledDate = Date })),
            ("POST", "/api/scheduledworkoutsessions/bulk-schedule", Json(new { workoutSessionId = h.Workout, adherentId = stranger, startDate = Date })),
            ("POST", "/api/scheduledmeals", Json(new { mealId = h.Meal, adherentId = stranger, scheduledDate = Date })),
            ("POST", "/api/scheduledmeals", Json(new { mealId = h.OtherMeal, adherentId = ApiTestHost.AdherentId, scheduledDate = Date })),
            ("POST", $"/api/scheduledmeals/{h.ScheduledMeal}/override", Json(new { actionType = "Replace", replacementMealId = h.OtherMeal })),
            ("POST", $"/api/workoutsessions/{h.Workout}/clients", Json(new { adherentIds = new[] { ApiTestHost.AdherentId, stranger } })),
            ("POST", "/api/workoutsessions", WorkoutForm(h.OtherExercise)),
            ("PUT", $"/api/workoutsessions/{h.Workout}", WorkoutForm(h.OtherExercise)),
            ("POST", "/api/meals", MealForm(h.OtherTab)),
        };
        foreach (var (method, url, body) in calls)
            Assert.True((await h.SendAsync(Who.Coach, method, url, body)).Status == 404, $"{method} {url}");
    }

    [Theory, InlineData("/api/food-check/off?name=riz"), InlineData("/api/food-check/resolve?name=riz&coachId=1"), InlineData("/api/debug/conversation/1")]
    public async Task Diagnostic_routes_do_not_exist_in_production(string url)
    {
        await using var h = await ApiTestHost.StartAsync();
        foreach (var who in Enum.GetValues<Who>()) Assert.Equal(404, (await h.SendAsync(who, "GET", url)).Status);
    }

    [Fact]
    public async Task Live_chat_reaches_only_the_conversation_members()
    {
        await using var h = await ApiTestHost.StartAsync();
        await Assert.ThrowsAnyAsync<WebSocketException>(() => HubClient.ConnectAsync(h, Who.Anonymous));

        await using var coach = await HubClient.ConnectAsync(h, Who.Coach);
        await using var adherent = await HubClient.ConnectAsync(h, Who.Adherent);
        await using var otherCoach = await HubClient.ConnectAsync(h, Who.OtherCoach);
        await using var otherAdherent = await HubClient.ConnectAsync(h, Who.OtherAdherent);

        Assert.Empty(await coach.InvokeAsync("JoinConversation", h.Conversation));
        Assert.Empty(await adherent.InvokeAsync("JoinConversation", h.Conversation));
        foreach (var outsider in new[] { otherCoach, otherAdherent })
        {
            Assert.Equal(["Error"], await outsider.InvokeAsync("JoinConversation", h.Conversation));
            Assert.Equal(["Error"], await outsider.InvokeAsync("SendMessage", h.Conversation, "intrus"));
            Assert.Equal(["Error"], await outsider.InvokeAsync("MarkAsRead", h.Message));
            Assert.Empty(await outsider.InvokeAsync("UserTyping", h.Conversation));
        }

        await coach.InvokeAsync("UserTyping", h.Conversation);
        await coach.InvokeAsync("SendMessage", h.Conversation, "Salut");
        await adherent.InvokeAsync("MarkAsRead", h.Message);

        // Un dernier appel sur chaque connexion ramasse tout ce qu'elle a reçu avant : rien de l'intrus, rien pour lui.
        Assert.Equal(["ReceiveMessage", "MessageRead"], await coach.ReceivedAsync(h.Conversation));
        Assert.Equal(["UserTyping", "ReceiveMessage", "MessageRead"], await adherent.ReceivedAsync(h.Conversation));
        Assert.DoesNotContain(otherCoach.All.Concat(otherAdherent.All), e => e != "Error");
        h.WithDb(db => Assert.DoesNotContain(db.Messages.AsNoTracking(), m => m.MessageText == "intrus"));
    }

    [Fact]
    public async Task Message_sent_through_the_site_arrives_live_even_when_the_conversation_is_closed()
    {
        await using var h = await ApiTestHost.StartAsync();
        await using var coach = await HubClient.ConnectAsync(h, Who.Coach);
        await using var phone = await HubClient.ConnectAsync(h, Who.Adherent);
        await using var otherCoach = await HubClient.ConnectAsync(h, Who.OtherCoach);
        await using var otherAdherent = await HubClient.ConnectAsync(h, Who.OtherAdherent);

        Assert.Equal(200, (await h.SendAsync(Who.Adherent, "POST", "/api/my/messages", Json(new { text = "Bonjour" }))).Status);
        Assert.Equal(204, (await h.SendAsync(Who.Coach, "PUT", $"/api/messages/conversation/{h.Conversation}/read")).Status);
        Assert.Equal(204, (await h.SendAsync(Who.Coach, "PUT", $"/api/messages/conversation/{h.Conversation}/read")).Status); // rien de neuf : pas d'événement

        foreach (var member in new[] { coach, phone })
            Assert.Equal(["ReceiveMessage", "ConversationRead"], await member.ReceivedAsync(h.Conversation));
        foreach (var outsider in new[] { otherCoach, otherAdherent })
            Assert.Empty(await outsider.ReceivedAsync(h.Conversation));
    }

    /// <summary>Client SignalR minimal (protocole JSON sur WebSocket), pour ne pas ajouter de dépendance.</summary>
    private sealed class HubClient : IAsyncDisposable
    {
        private readonly ClientWebSocket _ws = new();
        private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(20));
        private readonly Queue<string> _frames = new();
        private string _partial = "";
        private int _id;
        public List<string> All { get; } = [];

        public static async Task<HubClient> ConnectAsync(ApiTestHost h, Who who)
        {
            var c = new HubClient();
            if (h.Token(who) is { } token) c._ws.Options.SetRequestHeader("Authorization", "Bearer " + token);
            await c._ws.ConnectAsync(new Uri(h.BaseUrl.Replace("http", "ws") + "/hubs/message"), c._timeout.Token);
            await c.WriteAsync("{\"protocol\":\"json\",\"version\":1}");
            Assert.Equal("{}", await c.ReadAsync());
            return c;
        }

        /// <summary>Appelle le hub et renvoie les événements reçus jusqu'à la fin de l'appel.</summary>
        public async Task<List<string>> InvokeAsync(string method, params object[] args)
        {
            var id = (++_id).ToString();
            await WriteAsync(JsonSerializer.Serialize(new { type = 1, invocationId = id, target = method, arguments = args }));
            var events = new List<string>();
            while (true)
            {
                using var doc = JsonDocument.Parse(await ReadAsync());
                var type = doc.RootElement.GetProperty("type").GetInt32();
                if (type == 1) events.Add(doc.RootElement.GetProperty("target").GetString()!);
                if (type != 3 || doc.RootElement.GetProperty("invocationId").GetString() != id) continue;
                Assert.False(doc.RootElement.TryGetProperty("error", out var error), $"{method} : {error}");
                All.AddRange(events);
                return events;
            }
        }

        public async Task<List<string>> ReceivedAsync(int conversationId)
        {
            await InvokeAsync("LeaveConversation", conversationId);
            return All;
        }

        private Task WriteAsync(string json)
            => _ws.SendAsync(Encoding.UTF8.GetBytes(json + '\u001e'), WebSocketMessageType.Text, true, _timeout.Token);

        private async Task<string> ReadAsync()
        {
            var buffer = new byte[8192];
            while (_frames.Count == 0)
            {
                var r = await _ws.ReceiveAsync(buffer, _timeout.Token);
                var pieces = (_partial + Encoding.UTF8.GetString(buffer, 0, r.Count)).Split('\u001e');
                _partial = pieces[^1];
                foreach (var p in pieces[..^1]) _frames.Enqueue(p);
            }
            return _frames.Dequeue();
        }

        public ValueTask DisposeAsync()
        {
            _ws.Dispose();
            _timeout.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
