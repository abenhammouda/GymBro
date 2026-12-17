using CoachingApp.Core.Entities;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>
/// Import vidéo local : dictionnaire d'abord, puis quota, puis Gemini Vision (faux HTTP).
/// Passe par ImportFromLocalFilePathAsync (DetectWithQuotaAsync est privé). L'extraction de frames
/// tente de lancer ffmpeg sur un faux fichier : l'échec est attrapé par le service et donne 0 frame.
/// Les chemins YouTube (yt-dlp) et Drive (réseau) ne sont pas testés.
/// </summary>
public class VideoImportQuotaTests : IDisposable
{
    private const string BenchJson = "{\"exercise_name\":\"Cable Row\",\"category\":\"Dos\",\"confidence\":0.9}";

    private readonly TestDb _t = new();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "coachflow_tests_" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _uploadDirs = new();

    public VideoImportQuotaTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        _t.Dispose();
        try { Directory.Delete(_tempDir, true); } catch { }
        foreach (var d in _uploadDirs) try { Directory.Delete(d, true); } catch { }
    }

    private sealed class FakeRepo : IExerciseTemplateRepository
    {
        public List<ExerciseTemplate> Added { get; } = new();
        public Task<ExerciseTemplate> AddExerciseTemplateAsync(ExerciseTemplate t) { t.ExerciseTemplateId = Added.Count + 1; Added.Add(t); return Task.FromResult(t); }
        public Task<IEnumerable<ExerciseTemplate>> GetExerciseTemplatesByCoachIdAsync(int coachId, string? category = null) => throw new NotSupportedException();
        public Task<ExerciseTemplate?> GetExerciseTemplateByIdAsync(int id) => throw new NotSupportedException();
        public Task UpdateExerciseTemplateAsync(ExerciseTemplate t) => throw new NotSupportedException();
        public Task DeleteExerciseTemplateAsync(int id) => throw new NotSupportedException();
    }

    private (VideoImportService Svc, FakeRepo Repo) Build(FakeHttpHandler visionHandler)
    {
        var repo = new FakeRepo();
        var svc = new VideoImportService(
            repo,
            new ExerciseTemplateService(repo),
            TestDb.Vision(visionHandler),
            new YouTubeMetadataService(NullLogger<YouTubeMetadataService>.Instance),
            new GoogleDriveService(new FakeHttpClientFactory(FakeHttpHandler.Failing()), NullLogger<GoogleDriveService>.Instance),
            _t.Quota(),
            NullLogger<VideoImportService>.Instance);
        return (svc, repo);
    }

    private async Task<CoachingApp.Core.DTOs.VideoImportResult> Import(VideoImportService svc, string fileName, int coachId)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".tmp");
        await File.WriteAllBytesAsync(path, new byte[] { 0, 1, 2, 3 });
        _uploadDirs.Add(Path.Combine(Directory.GetCurrentDirectory(), "uploads", "exercise-videos", $"coach_{coachId}"));
        return await svc.ImportFromLocalFilePathAsync(path, fileName, coachId);
    }

    [Fact]
    public async Task Titre_reconnu_par_le_dictionnaire_ne_consomme_pas_de_quota_et_n_appelle_pas_Gemini()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(BenchJson);
        var (svc, _) = Build(handler);

        var r = await Import(svc, "Bench Press.mp4", coach.CoachId);

        Assert.True(r.IsSuccess);
        Assert.Equal("dictionary", r.DetectionMethod);
        Assert.Equal("Pectoraux", r.Category);
        Assert.Equal(0, handler.CallCount);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Dictionnaire_fonctionne_meme_quand_le_quota_est_epuise()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var handler = FakeHttpHandler.Returning(BenchJson);
        var (svc, _) = Build(handler);

        var r = await Import(svc, "Squat.mp4", coach.CoachId);

        Assert.Equal("dictionary", r.DetectionMethod);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Quota_epuise_detectionMethod_quota_aucun_appel_Gemini_et_l_import_continue()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, TestDb.DefaultNow.UtcDateTime, 100);
        var handler = FakeHttpHandler.Returning(BenchJson);
        var (svc, repo) = Build(handler);

        var r = await Import(svc, "Mystery Clip 42.mp4", coach.CoachId);

        Assert.True(r.IsSuccess);
        Assert.Equal("quota", r.DetectionMethod);
        Assert.Equal("Other", r.Category);
        Assert.Equal("Mystery Clip 42", r.Name);
        Assert.Single(repo.Added);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Detection_IA_reelle_ecrit_une_ligne_de_journal_et_utilise_le_resultat_Gemini()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Returning(BenchJson);
        var (svc, _) = Build(handler);

        var r = await Import(svc, "Mystery Clip 42.mp4", coach.CoachId);

        Assert.Equal("gemini", r.DetectionMethod);
        Assert.Equal("Cable Row", r.Name);
        Assert.Equal(1, handler.CallCount);
        var log = await _t.Db.AiUsageLogs.SingleAsync();
        Assert.Equal(CoachingApp.Core.Enums.AiFeature.ExerciseDetection, log.Feature);
        Assert.True(log.Success);
    }

    [Fact]
    public async Task Gemini_en_echec_detectionMethod_fallback_et_ligne_Success_false()
    {
        var coach = _t.AddCoach();
        var handler = FakeHttpHandler.Failing();
        var (svc, _) = Build(handler);

        var r = await Import(svc, "Mystery Clip 42.mp4", coach.CoachId);

        Assert.True(r.IsSuccess);
        Assert.Equal("fallback", r.DetectionMethod);
        Assert.Equal(1, handler.CallCount);
        Assert.False((await _t.Db.AiUsageLogs.SingleAsync()).Success);
    }
}
