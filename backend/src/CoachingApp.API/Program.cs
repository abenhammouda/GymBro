using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using CoachingApp.Infrastructure.Data;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Services;
using CoachingApp.Infrastructure.Repositories;
using CoachingApp.Infrastructure.Hubs;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configure Database
builder.Services.AddDbContext<CoachingDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Configure JWT Authentication
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
// B-002 : aucun secret dans appsettings.json. En local : user-secrets ; sur l'hébergeur : appsettings.Production.json
// (non versionné) ou variable d'environnement JwtSettings__SecretKey.
var secretKey = jwtSettings["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey) || Encoding.UTF8.GetByteCount(secretKey) < 32)
    throw new InvalidOperationException(
        "JwtSettings:SecretKey absent ou trop court (32 octets minimum). En local : " +
        "dotnet user-secrets set \"JwtSettings:SecretKey\" \"<clé aléatoire>\" --project backend/src/CoachingApp.API");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidateAudience = true,
        ValidAudience = jwtSettings["Audience"],
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };

    // Configure JWT for SignalR (token from query string)
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }
            
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

// Register Services
builder.Services.AddScoped<ITokenService, TokenService>();
// En développement sans réglages SMTP, les codes (vérification, mot de passe oublié) sont écrits dans la sortie au lieu d'être envoyés.
if (builder.Environment.IsDevelopment() && !EmailService.IsConfigured(builder.Configuration))
    builder.Services.AddScoped<IEmailService, DevLogEmailService>();
else
    builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
builder.Services.AddScoped<ISmsService, SmsService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<InvitationService>(); // B-011
builder.Services.AddScoped<MySpaceService>(); // B-012
builder.Services.AddScoped<AccessControlService>(); // B-010 : qui a accès à quoi

// Register Repositories
builder.Services.AddScoped<ICoachRepository, CoachRepository>();
builder.Services.AddScoped<IAdherentRepository, AdherentRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IExerciseTemplateRepository, ExerciseTemplateRepository>();
builder.Services.AddScoped<IProgramTemplateRepository, ProgramTemplateRepository>();
builder.Services.AddScoped<IWorkoutSessionRepository, WorkoutSessionRepository>();

// Register Exercise Template Service
builder.Services.AddScoped<ExerciseTemplateService>();

// Register Video Import Services (AI-powered exercise detection)
builder.Services.AddScoped<VideoImportService>();
builder.Services.AddScoped<GeminiVisionService>();
builder.Services.AddScoped<YouTubeMetadataService>();
builder.Services.AddScoped<GoogleDriveService>();

// Register Program Template Service
builder.Services.AddScoped<ProgramTemplateService>();

// Register Workout Session Service
builder.Services.AddScoped<WorkoutSessionService>();

// Register Scheduled Workout Session Service
builder.Services.AddScoped<IScheduledWorkoutSessionService, ScheduledWorkoutSessionService>();

// Register Image Services
builder.Services.AddHttpClient(); // Required for PexelsImageService
builder.Services.AddScoped<PexelsImageService>();
builder.Services.AddScoped<MuscleGroupImageService>();
builder.Services.AddScoped<WorkoutImageAssignmentService>();

// Register Meal Services
builder.Services.AddScoped<MealTabService>();
builder.Services.AddScoped<MealService>();
builder.Services.AddScoped<IScheduledMealService, ScheduledMealService>();

// Register Nutrition AI services (Gemini normalization + CIQUAL lookup)
// OpenAiService is kept on disk but not registered — switch back by swapping the line below.
builder.Services.AddScoped<GeminiFoodNormalizerService>();
builder.Services.AddScoped<OpenFoodFactsService>(); // B-005 : gratuit, limiteur global (OpenFoodFactsService.MaxSearchesPerMinute, 6/min)
builder.Services.AddScoped<NutritionCalculatorService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AiQuotaService>();
builder.Services.AddScoped<CoachingApp.Infrastructure.Data.Seeds.NutritionSeeder>();

// Register Progress & Macro Services
builder.Services.AddScoped<MacroPlanService>();
builder.Services.AddScoped<WeeklyProgressService>();

// Register Supplement Set Service
builder.Services.AddScoped<SupplementSetService>();

// Configure CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "https://localhost:5173", "http://localhost:5174", "https://localhost:5174", "http://localhost:8089")
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials(); // Required for SignalR
    });
});

// Configure SignalR
builder.Services.AddSignalR();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Disable HTTPS redirection in development for SignalR
// app.UseHttpsRedirection();

app.UseCors("AllowAll");

// Ensure uploads directory exists before serving static files
var uploadsPath = Path.Combine(builder.Environment.ContentRootPath, "uploads");
if (!Directory.Exists(uploadsPath))
{
    Directory.CreateDirectory(uploadsPath);
}

// Serve uploaded videos as static files
app.UseStaticFiles(new Microsoft.AspNetCore.Builder.StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

app.UseAuthentication();
app.UseAuthorization();

// Seed CIQUAL nutrition reference (idempotent — runs only if table is empty)
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<CoachingApp.Infrastructure.Data.Seeds.NutritionSeeder>();
    await seeder.SeedIfEmptyAsync();
}

app.MapControllers();

// Map SignalR hubs
app.MapHub<MessageHub>("/hubs/message");

app.Run();
