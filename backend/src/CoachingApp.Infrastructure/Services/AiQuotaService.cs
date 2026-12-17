using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Quota mensuel d'appels IA (Gemini) par coach, selon son palier d'abonnement.
/// Une ligne AiUsageLog = un appel réellement envoyé au fournisseur (réussi ou non).
/// Période = mois civil UTC courant.
/// </summary>
public class AiQuotaService
{
    /// <summary>Limite d'un coach sans palier (= limite Starter).</summary>
    public const int DefaultMonthlyLimit = 100;

    private readonly CoachingDbContext _db;
    private readonly TimeProvider _time;

    public AiQuotaService(CoachingDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task<AiQuotaStatus> GetStatusAsync(int coachId)
    {
        var (start, end) = CurrentPeriod();
        var limit = await GetLimitAsync(coachId);
        var used = await CountUsedAsync(coachId, start, end);
        return new AiQuotaStatus(used, limit, Math.Max(0, limit - used), start, end);
    }

    /// <summary>
    /// Réserve un appel IA. Renvoie false (et n'écrit rien) si la limite est atteinte.
    /// À appeler juste avant l'appel au fournisseur, jamais sur un chemin gratuit.
    /// Pour pouvoir marquer l'appel en échec ensuite, utiliser <see cref="ConsumeAsync"/>.
    /// </summary>
    public async Task<bool> TryConsumeAsync(int coachId, AiFeature feature, string model)
        => await ConsumeAsync(coachId, feature, model) != null;

    /// <summary>
    /// Comme <see cref="TryConsumeAsync"/> mais renvoie la ligne écrite (null si quota atteint),
    /// pour <see cref="MarkFailedAsync"/>.
    ///
    /// Concurrence : on écrit la ligne d'abord, puis on recompte ; si le total dépasse la limite,
    /// la ligne est retirée et l'appel refusé. Chaque requête compte après avoir écrit, donc deux
    /// requêtes simultanées ne peuvent pas toutes les deux passer au-dessus de la limite : le
    /// dépassement est nul (au pire, deux requêtes simultanées à la dernière unité sont refusées
    /// toutes les deux, par excès de prudence).
    /// </summary>
    public async Task<AiUsageLog?> ConsumeAsync(int coachId, AiFeature feature, string model)
    {
        var (start, end) = CurrentPeriod();
        var limit = await GetLimitAsync(coachId);

        // Rapide : inutile d'écrire si déjà plein.
        if (await CountUsedAsync(coachId, start, end) >= limit)
            return null;

        var log = new AiUsageLog
        {
            CoachId = coachId,
            Feature = feature,
            Model = model.Length > 100 ? model[..100] : model,
            Success = true,
            CreatedAt = _time.GetUtcNow().UtcDateTime
        };
        _db.AiUsageLogs.Add(log);
        await _db.SaveChangesAsync();

        // Revérification après écriture (voir remarque sur la concurrence).
        if (await CountUsedAsync(coachId, start, end) > limit)
        {
            _db.AiUsageLogs.Remove(log);
            await _db.SaveChangesAsync();
            return null;
        }

        return log;
    }

    /// <summary>Marque un appel envoyé comme échoué (l'appel reste compté).</summary>
    public async Task MarkFailedAsync(AiUsageLog? log)
    {
        if (log == null) return;
        log.Success = false;
        await _db.SaveChangesAsync();
    }

    private async Task<int> GetLimitAsync(int coachId)
    {
        var tierLimit = await _db.Coaches
            .Where(c => c.CoachId == coachId)
            .Select(c => c.SubscriptionTier != null ? (int?)c.SubscriptionTier.MonthlyAiAnalyses : null)
            .FirstOrDefaultAsync();
        return tierLimit is > 0 ? tierLimit.Value : DefaultMonthlyLimit;
    }

    private Task<int> CountUsedAsync(int coachId, DateTime start, DateTime end)
        => _db.AiUsageLogs.CountAsync(l => l.CoachId == coachId && l.CreatedAt >= start && l.CreatedAt < end);

    private (DateTime Start, DateTime End) CurrentPeriod()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (start, start.AddMonths(1));
    }
}
