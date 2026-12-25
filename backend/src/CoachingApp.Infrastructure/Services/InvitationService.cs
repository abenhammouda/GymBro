using System.Security.Cryptography;
using System.Text;
using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Infrastructure.Services;

/// <summary>Refus d'une règle métier : code stable pour le site, message lisible, statut HTTP.</summary>
public class InvitationException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>
/// Invitation d'un adhérent et démarrage du suivi (B-011). Un suivi est « en cours » s'il est actif ou en pause ;
/// un adhérent n'en a qu'un à la fois (règle aussi portée par un index unique en base).
/// </summary>
public class InvitationService
{
    public const int ValidityDays = 7;
    public const int MaxPerDay = 30;            // borne les e-mails envoyés par un coach
    public const int DefaultMaxClients = 50;    // coach sans palier : limite du premier palier

    private readonly CoachingDbContext _db;
    private readonly IEmailService _email;
    private readonly TimeProvider _clock;

    public InvitationService(CoachingDbContext db, IEmailService email, TimeProvider clock)
    {
        _db = db;
        _email = email;
        _clock = clock;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    // ───────────── Côté coach ─────────────

    /// <param name="webUrl">Adresse du site pour le lien de l'e-mail ; null = l'e-mail n'est pas envoyé.</param>
    public async Task<CreatedInvitationDto> CreateAsync(int coachId, CreateInvitationRequest request, string? webUrl)
    {
        var now = Now;
        var firstName = request.FirstName.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (firstName.Length == 0) throw new InvitationException(400, "invalid", "Indique le prénom de ton adhérent.");
        if (request.PlannedEndDate is { } end && end.Date <= (request.StartDate ?? now).Date)
            throw new InvitationException(400, "invalid", "La fin prévue doit être après le début du suivi.");

        var coach = await _db.Coaches.FindAsync(coachId)
            ?? throw new InvitationException(404, "not_found", "Coach introuvable.");
        await EnsureRoomAsync(coachId, "Tu as atteint le nombre d'adhérents de ton abonnement.");
        if (await _db.Invitations.CountAsync(i => i.CoachId == coachId && i.CreatedAt > now.AddDays(-1)) >= MaxPerDay)
            throw new InvitationException(429, "too_many", $"Tu as créé {MaxPerDay} invitations en 24 heures. Réessaie demain.");

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var invitation = new Invitation
        {
            CoachId = coachId,
            TokenHash = Hash(token),
            FirstName = firstName,
            Email = email,
            Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim(),
            StartDate = request.StartDate?.Date,
            PlannedEndDate = request.PlannedEndDate?.Date,
            CreatedAt = now,
            ExpiresAt = now.AddDays(ValidityDays)
        };
        _db.Invitations.Add(invitation);
        await _db.SaveChangesAsync();

        // Un e-mail en échec n'annule rien : le coach a le lien et peut l'envoyer lui-même.
        var sent = email != null && webUrl != null && await _email.SendInvitationEmailAsync(
            email, firstName, coach.Name, $"{webUrl.TrimEnd('/')}/invitation/{token}", invitation.Message);

        return Fill(new CreatedInvitationDto { Token = token, EmailSent = sent }, invitation, now);
    }

    /// <summary>Invitations des 30 derniers jours, sauf celles déjà acceptées (l'adhérent est alors dans la liste des clients).</summary>
    public async Task<List<InvitationDto>> GetForCoachAsync(int coachId)
    {
        var now = Now;
        var items = await _db.Invitations.AsNoTracking()
            .Where(i => i.CoachId == coachId && i.AcceptedAt == null && i.CanceledAt == null && i.CreatedAt > now.AddDays(-30))
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();
        return items.Select(i => Fill(new InvitationDto(), i, now)).ToList();
    }

    public async Task CancelAsync(int coachId, int invitationId)
    {
        var now = Now;
        var changed = await _db.Invitations
            .Where(i => i.InvitationId == invitationId && i.CoachId == coachId && i.AcceptedAt == null && i.CanceledAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.CanceledAt, now));
        if (changed == 0) throw new InvitationException(404, "not_found", "Invitation introuvable ou déjà acceptée.");
    }

    // ───────────── Côté adhérent ─────────────

    public async Task<InvitationPublicDto> GetByTokenAsync(string token)
    {
        var (i, now) = (await FindAsync(token), Now);
        var status = StatusOf(i, now);
        var dto = new InvitationPublicDto { Status = status, FirstName = i.FirstName, ExpiresAt = Utc(i.ExpiresAt) };
        if (status != "Pending") return dto;

        dto.Email = i.Email;
        dto.Message = i.Message;
        dto.PlannedEndDate = i.PlannedEndDate;
        dto.CoachId = i.CoachId;
        dto.CoachName = i.Coach.Name;
        dto.CoachSpecialization = i.Coach.Specialization;
        dto.CoachPicture = i.Coach.ProfilePicture;
        return dto;
    }

    public async Task DeclineAsync(string token)
    {
        var (i, now) = (await FindAsync(token), Now);
        EnsurePending(i, now);
        await _db.Invitations.Where(x => x.InvitationId == i.InvitationId && x.AcceptedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DeclinedAt, now));
    }

    public async Task<CoachClient> AcceptAsync(int adherentId, AcceptInvitationRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();
        var (invitation, now) = (await FindAsync(request.Token), Now);
        EnsurePending(invitation, now);
        if (!await _db.Adherents.AnyAsync(a => a.AdherentId == adherentId))
            throw new InvitationException(404, "not_found", "Compte adhérent introuvable.");

        var relations = await _db.CoachClients.Where(cc => cc.AdherentId == adherentId).ToListAsync();
        var mine = relations.FirstOrDefault(cc => cc.CoachId == invitation.CoachId);
        if (mine != null && IsOngoing(mine.Status))
            throw new InvitationException(409, "already_linked", "Ce coach te suit déjà.");
        var current = relations.Where(cc => IsOngoing(cc.Status)).ToList();
        if (current.Count > 0 && !request.EndCurrentCoach)
            throw new InvitationException(409, "has_active_coach", "Tu as déjà un coach. Tu ne peux en avoir qu'un à la fois.");
        await EnsureRoomAsync(invitation.CoachId, "Ton coach a atteint le nombre d'adhérents de son abonnement. Préviens-le, ton invitation reste valable.");

        // Lien à usage unique : une seule acceptation passe, même si deux arrivent en même temps.
        var claimed = await _db.Invitations
            .Where(i => i.InvitationId == invitation.InvitationId && i.AcceptedAt == null && i.CanceledAt == null && i.DeclinedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.AcceptedAt, now));
        if (claimed == 0) throw new InvitationException(410, "used", "Cette invitation a déjà été utilisée.");

        foreach (var old in current)
        {
            old.Status = CoachClientStatus.Inactive;
            old.EndDate = now;
            old.InactiveReason = "Suivi terminé par l'adhérent";
            old.EndedByAdherent = true;
        }

        var relation = mine ?? new CoachClient { CoachId = invitation.CoachId, AdherentId = adherentId, CreatedAt = now };
        relation.Status = CoachClientStatus.Active;
        relation.StartDate = invitation.StartDate > now ? invitation.StartDate.Value : now;
        relation.EndDate = invitation.PlannedEndDate;
        relation.InactiveReason = null;
        relation.EndedByAdherent = false;
        var hasPast = relations.Any(cc => cc.CoachId != invitation.CoachId);
        relation.HistorySharedUntil = hasPast ? now : null;
        relation.ShareMeasures = hasPast && request.ShareMeasures;
        relation.ShareSessions = hasPast && request.ShareSessions;
        relation.SharePhotos = hasPast && request.SharePhotos;

        try
        {
            await _db.SaveChangesAsync(); // l'ancien suivi d'abord : l'index n'en accepte qu'un en cours
            if (mine == null)
            {
                _db.CoachClients.Add(relation);
                await _db.SaveChangesAsync();
            }
        }
        catch (DbUpdateException)
        {
            throw new InvitationException(409, "has_active_coach", "Tu as déjà un coach. Recharge la page.");
        }
        await transaction.CommitAsync();
        return relation;
    }

    /// <summary>Ce que l'adhérent a accepté de partager de ses suivis précédents, jusqu'au jour de son choix.</summary>
    public async Task<SharedHistoryDto?> GetSharedHistoryAsync(CoachClient cc)
    {
        if (cc.HistorySharedUntil is not { } until || !(cc.ShareMeasures || cc.ShareSessions || cc.SharePhotos)) return null;
        var history = new SharedHistoryDto();

        if (cc.ShareMeasures || cc.SharePhotos)
        {
            var reports = await _db.ProgressReports.AsNoTracking().Include(r => r.ProgressPhotos)
                .Where(r => r.CoachClient.AdherentId == cc.AdherentId && r.CoachClientId != cc.CoachClientId && r.ReportDate <= until)
                .OrderBy(r => r.ReportDate).ToListAsync();
            // Les notes du bilan s'adressaient à l'ancien coach : jamais transmises.
            history.Progress = reports.Select(r => new SharedProgressDto
            {
                Date = r.ReportDate,
                Weight = cc.ShareMeasures ? r.CurrentWeight : null,
                Photos = cc.SharePhotos
                    ? r.ProgressPhotos.Select(p => new ProgressPhotoDto { ProgressPhotoId = p.ProgressPhotoId, PhotoUrl = p.PhotoUrl, PhotoType = p.PhotoType.ToString() }).ToList()
                    : []
            }).Where(p => p.Weight != null || p.Photos.Count > 0).ToList();
        }

        if (cc.ShareSessions)
            history.Sessions = await _db.ScheduledWorkoutSessions.AsNoTracking()
                .Where(s => s.AdherentId == cc.AdherentId && s.WorkoutSession.CoachId != cc.CoachId
                    && s.Status == "completed" && s.ScheduledDate <= until)
                .OrderByDescending(s => s.ScheduledDate)
                .Select(s => new SharedSessionDto { Date = s.ScheduledDate, Name = s.WorkoutSession.Name })
                .ToListAsync();

        return history;
    }

    // ───────────── Règles communes ─────────────

    public static bool IsOngoing(CoachClientStatus status) => status is CoachClientStatus.Active or CoachClientStatus.Paused;

    /// <summary>Un coach relance un suivi arrêté : refusé si l'adhérent l'a arrêté lui-même ou suit un autre coach.</summary>
    public async Task EnsureCanResumeAsync(CoachClient cc)
    {
        // Même message dans les deux cas : l'ancien coach n'apprend pas l'existence d'un nouveau.
        var other = await _db.CoachClients.AnyAsync(x => x.AdherentId == cc.AdherentId && x.CoachClientId != cc.CoachClientId
            && (x.Status == CoachClientStatus.Active || x.Status == CoachClientStatus.Paused));
        if (cc.EndedByAdherent || other)
            throw new InvitationException(409, "needs_invitation", "Pour reprendre ce suivi, envoie une nouvelle invitation à cet adhérent.");
        await EnsureRoomAsync(cc.CoachId, "Tu as atteint le nombre d'adhérents de ton abonnement.");
    }

    private async Task EnsureRoomAsync(int coachId, string message)
    {
        var max = await _db.Coaches.Where(c => c.CoachId == coachId)
            .Select(c => c.SubscriptionTier != null ? c.SubscriptionTier.MaxClients : null).FirstOrDefaultAsync() ?? DefaultMaxClients;
        var count = await _db.CoachClients.CountAsync(cc => cc.CoachId == coachId
            && (cc.Status == CoachClientStatus.Active || cc.Status == CoachClientStatus.Paused));
        if (count >= max) throw new InvitationException(409, "coach_full", message);
    }

    private async Task<Invitation> FindAsync(string token)
    {
        var hash = Hash(token ?? string.Empty);
        return await _db.Invitations.AsNoTracking().Include(i => i.Coach).FirstOrDefaultAsync(i => i.TokenHash == hash)
            ?? throw new InvitationException(404, "not_found", "Cette invitation n'existe pas.");
    }

    private static void EnsurePending(Invitation i, DateTime now)
    {
        var status = StatusOf(i, now);
        if (status != "Pending") throw new InvitationException(410, status.ToLowerInvariant(), "Cette invitation n'est plus valable.");
    }

    private static string StatusOf(Invitation i, DateTime now) =>
        i.AcceptedAt != null ? "Accepted"
        : i.CanceledAt != null ? "Canceled"
        : i.DeclinedAt != null ? "Declined"
        : i.ExpiresAt <= now ? "Expired" : "Pending";

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static T Fill<T>(T dto, Invitation i, DateTime now) where T : InvitationDto
    {
        dto.InvitationId = i.InvitationId;
        dto.FirstName = i.FirstName;
        dto.Email = i.Email;
        dto.Status = StatusOf(i, now);
        dto.CreatedAt = Utc(i.CreatedAt);
        dto.ExpiresAt = Utc(i.ExpiresAt);
        return dto;
    }
}
