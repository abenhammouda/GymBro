using System.Net.Http.Headers;
using System.Text;
using CoachingApp.API.Controllers;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Data;
using CoachingApp.Infrastructure.Hubs;
using CoachingApp.Infrastructure.Repositories;
using CoachingApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace CoachingApp.Tests;

public enum Who { Anonymous, Coach, Adherent, OtherCoach, OtherAdherent }

/// <summary>
/// L'API réelle (contrôleurs, jetons JWT, hub) sur un port local libre, base SQLite en mémoire, aucun réseau externe.
/// Les numéros se croisent exprès : le coach 1 suit l'adhérent 2, le coach 2 suit l'adhérent 1. Une route qui
/// oublierait de vérifier le type d'utilisateur laisserait donc passer l'étranger qui porte le même numéro.
/// </summary>
public sealed class ApiTestHost : IAsyncDisposable
{
    public const int CoachId = 1, AdherentId = 2, OtherCoachId = 2, OtherAdherentId = 1;

    private readonly SqliteConnection _connection = new($"DataSource=api-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
    private readonly WebApplication _app;
    private readonly HttpClient _http;

    public int Relation, Conversation, Message, Program, Exercise, OtherExercise, Workout, ScheduledWorkout,
        Tab, OtherTab, Meal, OtherMeal, UnplannedMeal, Ingredient, ScheduledMeal;
    public string BaseUrl { get; }
    public FakeClock Clock { get; private init; } = null!;
    public FakeEmailService Emails { get; private init; } = null!;

    private ApiTestHost(WebApplication app)
    {
        _app = app;
        BaseUrl = app.Urls.First();
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl) };
    }

    public static async Task<ApiTestHost> StartAsync(string environment = "Production")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            ApplicationName = typeof(ApiTestHost).Assembly.GetName().Name,
            ContentRootPath = Directory.CreateTempSubdirectory("coachflow-tests").FullName // aucun appsettings lu
        });
        builder.Logging.ClearProviders();
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var emails = new FakeEmailService();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:SecretKey"] = new string('k', 48),
            ["GeminiApi:ApiKey"] = "fake-key-no-network",
            ["ExternalApis:PexelsApiKey"] = "fake-key-no-network"
        });

        var s = builder.Services;
        s.AddControllers().AddApplicationPart(typeof(MealsController).Assembly);
        s.AddSignalR();
        s.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
            o.TokenValidationParameters = new TokenValidationParameters
            {
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('k', 48))),
                ValidIssuer = "CoachingApp",
                ValidAudience = "CoachingAppUsers"
            });
        s.AddAuthorization();
        s.AddSingleton<IHttpClientFactory>(new FakeHttpClientFactory(FakeHttpHandler.Failing()));
        s.AddSingleton<TimeProvider>(clock);
        s.AddSingleton<IEmailService>(emails);
        s.AddScoped<InvitationService>();
        s.AddScoped<MySpaceService>();
        s.AddScoped<AccessControlService>();
        s.AddScoped<ITokenService, TokenService>();
        s.AddScoped<IMessageService, MessageService>();
        s.AddScoped<IMessageRepository, MessageRepository>();
        s.AddScoped<IConversationRepository, ConversationRepository>();
        s.AddScoped<IExerciseTemplateRepository, ExerciseTemplateRepository>();
        s.AddScoped<IProgramTemplateRepository, ProgramTemplateRepository>();
        s.AddScoped<IWorkoutSessionRepository, WorkoutSessionRepository>();
        s.AddScoped<IScheduledWorkoutSessionService, ScheduledWorkoutSessionService>();
        s.AddScoped<IScheduledMealService, ScheduledMealService>();
        foreach (var t in new[]
        {
            typeof(ExerciseTemplateService), typeof(VideoImportService), typeof(GeminiVisionService), typeof(YouTubeMetadataService),
            typeof(GoogleDriveService), typeof(ProgramTemplateService), typeof(WorkoutSessionService), typeof(PexelsImageService),
            typeof(MuscleGroupImageService), typeof(WorkoutImageAssignmentService), typeof(MealTabService), typeof(MealService),
            typeof(GeminiFoodNormalizerService), typeof(OpenFoodFactsService), typeof(NutritionCalculatorService),
            typeof(AiQuotaService), typeof(MacroPlanService), typeof(WeeklyProgressService), typeof(SupplementSetService)
        }) s.AddScoped(t);

        ApiTestHost? host = null;
        s.AddScoped<CoachingDbContext>(_ => new SqliteContext(
            new DbContextOptionsBuilder<CoachingDbContext>().UseSqlite(host!._connection.ConnectionString).Options));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHub<MessageHub>("/hubs/message");
        app.Urls.Clear();
        await app.StartAsync();

        host = new ApiTestHost(app) { Clock = clock, Emails = emails };
        host._connection.Open(); // garde la base en mémoire vivante
        host.WithDb(host.Seed);
        return host;
    }

    /// <summary>SQLite ne sait pas trier un TimeSpan (SQL Server oui) : stocké en nombre, pour les tests seulement.</summary>
    private sealed class SqliteContext(DbContextOptions<CoachingDbContext> options) : CoachingDbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder c) => c.Properties<TimeSpan>().HaveConversion<long>();
    }

    public void WithDb(Action<CoachingDbContext> action)
    {
        using var scope = _app.Services.CreateScope();
        action(scope.ServiceProvider.GetRequiredService<CoachingDbContext>());
    }

    private void Seed(CoachingDbContext db)
    {
        db.Database.EnsureCreated();
        for (var i = 1; i <= 2; i++)
        {
            db.Coaches.Add(new Coach { CoachId = i, Name = $"Coach {i}", Email = $"c{i}@test.local", PasswordHash = "x" });
            db.Adherents.Add(new Adherent { AdherentId = i, Name = $"Adherent {i}", Email = $"a{i}@test.local", PasswordHash = "x" });
        }
        db.SaveChanges();

        var relation = new CoachClient { CoachId = CoachId, AdherentId = AdherentId, StartDate = DateTime.UtcNow };
        db.CoachClients.AddRange(relation, new CoachClient { CoachId = OtherCoachId, AdherentId = OtherAdherentId, StartDate = DateTime.UtcNow });
        db.SaveChanges();

        var conversation = new Conversation { CoachClientId = relation.CoachClientId };
        conversation.Messages.Add(new Message { SenderId = CoachId, SenderType = SenderType.Coach, MessageText = "Bonjour" });
        var program = new ProgramTemplate { CoachId = CoachId, Name = "Programme", Duration = 4 };
        var exercise = new ExerciseTemplate { CoachId = CoachId, Name = "Squat", Category = "Jambes" };
        var otherExercise = new ExerciseTemplate { CoachId = OtherCoachId, Name = "Curl", Category = "Bras" };
        var workout = new WorkoutSession { CoachId = CoachId, Name = "Séance", Category = "LowerBody", CoverImageUrl = "/x.jpg" };
        var tab = new MealTab { CoachId = CoachId, Name = "1st" };
        var otherTab = new MealTab { CoachId = OtherCoachId, Name = "1st" };
        var ingredient = new MealIngredient { Name = "Riz", QuantityGrams = 100, Calories = 130, MacroSource = MacroSource.Manual };
        var meal = new Meal { MealTab = tab, Name = "Déjeuner", Ingredients = [ingredient] };
        var otherMeal = new Meal { MealTab = otherTab, Name = "Autre" };
        var unplannedMeal = new Meal { MealTab = tab, Name = "Libre" };
        var scheduledWorkout = new ScheduledWorkoutSession { WorkoutSession = workout, AdherentId = AdherentId, ScheduledDate = PlannedOn };
        var scheduledMeal = new ScheduledMeal { Meal = meal, AdherentId = AdherentId, ScheduledDate = PlannedOn };
        db.AddRange(conversation, program, exercise, otherExercise, workout, tab, otherTab, meal, otherMeal, unplannedMeal, scheduledWorkout, scheduledMeal,
            new MealOverride { ScheduledMeal = scheduledMeal },
            new WorkoutSessionClient { WorkoutSession = workout, AdherentId = AdherentId },
            new MacroPlan { CoachClientId = relation.CoachClientId, Calories = 2000, StartDate = DateTime.UtcNow });
        db.SaveChanges();

        (Relation, Conversation, Message) = (relation.CoachClientId, conversation.ConversationId, conversation.Messages.First().MessageId);
        (Program, Exercise, OtherExercise) = (program.ProgramTemplateId, exercise.ExerciseTemplateId, otherExercise.ExerciseTemplateId);
        (Workout, ScheduledWorkout) = (workout.WorkoutSessionId, scheduledWorkout.ScheduledWorkoutSessionId);
        (Tab, OtherTab, Meal, OtherMeal) = (tab.MealTabId, otherTab.MealTabId, meal.MealId, otherMeal.MealId);
        UnplannedMeal = unplannedMeal.MealId;
        (Ingredient, ScheduledMeal) = (ingredient.MealIngredientId, scheduledMeal.ScheduledMealId);
    }

    public static readonly DateTime PlannedOn = new(2027, 1, 4);

    public string? Token(Who who)
    {
        if (who == Who.Anonymous) return null;
        var (id, type) = who switch
        {
            Who.Coach => (CoachId, "Coach"),
            Who.OtherCoach => (OtherCoachId, "Coach"),
            Who.Adherent => (AdherentId, "Adherent"),
            _ => (OtherAdherentId, "Adherent")
        };
        using var scope = _app.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(id, type, "x@test.local");
    }

    public async Task<(int Status, string Body)> SendAsync(Who who, string method, string url, HttpContent? body = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = body };
        if (Token(who) is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _connection.Dispose();
    }
}
