using CoachingApp.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Tests;

public class AiQuotaServiceTests : IDisposable
{
    private readonly TestDb _t = new();
    public void Dispose() => _t.Dispose();

    private static DateTime Utc(int y, int m, int d, int h = 0, int mi = 0, int s = 0) =>
        new(y, m, d, h, mi, s, DateTimeKind.Utc);

    [Fact]
    public async Task Sous_la_limite_la_consommation_passe_et_ecrit_une_ligne()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 2), 5);

        var ok = await _t.Quota().TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m");

        Assert.True(ok);
        Assert.Equal(6, await _t.Db.AiUsageLogs.CountAsync(l => l.CoachId == coach.CoachId));
    }

    [Fact]
    public async Task A_la_limite_le_dernier_passe_puis_le_suivant_est_refuse_sans_rien_ecrire()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 2), 99);
        var q = _t.Quota();

        Assert.True(await q.TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m")); // 100e
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());

        Assert.False(await q.TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m")); // 101e
        Assert.Null(await q.ConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m"));
        Assert.Equal(100, await _t.Db.AiUsageLogs.CountAsync());
    }

    [Fact]
    public async Task Coach_sans_palier_a_100()
    {
        var coach = _t.AddCoach(tierId: null);
        var s = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(100, s.Limit);
    }

    [Fact]
    public async Task Paliers_Starter_100_Pro_300_Premium_1000()
    {
        Assert.Equal(100, (await _t.Quota().GetStatusAsync(_t.AddCoach(1).CoachId)).Limit);
        Assert.Equal(300, (await _t.Quota().GetStatusAsync(_t.AddCoach(2).CoachId)).Limit);
        Assert.Equal(1000, (await _t.Quota().GetStatusAsync(_t.AddCoach(3).CoachId)).Limit);
    }

    [Fact]
    public async Task Palier_Pro_autorise_300_appels_pas_301()
    {
        var coach = _t.AddCoach(2);
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 3), 299);
        var q = _t.Quota();
        Assert.True(await q.TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m"));
        Assert.False(await q.TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m"));
    }

    [Fact]
    public async Task Palier_a_zero_retombe_sur_100()
    {
        var tier = await _t.Db.SubscriptionTiers.FirstAsync(t => t.SubscriptionTierId == 2);
        tier.MonthlyAiAnalyses = 0;
        await _t.Db.SaveChangesAsync();
        var coach = _t.AddCoach(2);

        Assert.Equal(100, (await _t.Quota().GetStatusAsync(coach.CoachId)).Limit);
    }

    [Fact]
    public async Task Un_appel_marque_en_echec_compte_quand_meme()
    {
        var coach = _t.AddCoach();
        var q = _t.Quota();
        var log = await q.ConsumeAsync(coach.CoachId, AiFeature.ExerciseDetection, "m");
        await q.MarkFailedAsync(log);

        var s = await q.GetStatusAsync(coach.CoachId);
        Assert.Equal(1, s.Used);
        Assert.False((await _t.Db.AiUsageLogs.SingleAsync()).Success);
    }

    [Fact]
    public async Task MarkFailed_avec_null_ne_fait_rien()
    {
        await _t.Quota().MarkFailedAsync(null);
        Assert.Empty(await _t.Db.AiUsageLogs.ToListAsync());
    }

    [Fact]
    public async Task Les_lignes_du_mois_precedent_ne_comptent_plus()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 10, 15), 100); // octobre plein

        var q = _t.Quota(); // horloge : 14 novembre
        Assert.Equal(0, (await q.GetStatusAsync(coach.CoachId)).Used);
        Assert.True(await q.TryConsumeAsync(coach.CoachId, AiFeature.FoodMacros, "m"));
    }

    [Fact]
    public async Task Frontiere_de_mois_31_235959_compte_pour_octobre_1er_000000_pour_novembre()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 10, 31, 23, 59, 59), 1);
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 1, 0, 0, 0), 1);

        // En novembre : seule la ligne du 1er novembre 00:00:00 compte
        _t.Clock.Set(new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, (await _t.Quota().GetStatusAsync(coach.CoachId)).Used);

        // Le 1er novembre 00:00:00 pile, la période est novembre
        _t.Clock.Set(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        var nov = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(1, nov.Used);
        Assert.Equal(Utc(2026, 11, 1), nov.PeriodStart);

        // Le 31 octobre 23:59:59 : seule la ligne d'octobre compte (borne de fin exclusive)
        _t.Clock.Set(new DateTimeOffset(2026, 10, 31, 23, 59, 59, TimeSpan.Zero));
        var oct = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(1, oct.Used);
        Assert.Equal(Utc(2026, 11, 1), oct.PeriodEnd);
    }

    [Fact]
    public async Task Une_heure_locale_non_UTC_est_ramenee_au_mois_UTC()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 10, 31, 23, 30, 0), 3);
        // 1er nov. 00:30 a +01:00 = 31 oct. 23:30 UTC : encore octobre
        _t.Clock.Set(new DateTimeOffset(2026, 11, 1, 0, 30, 0, TimeSpan.FromHours(1)));

        var s = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(3, s.Used);
        Assert.Equal(Utc(2026, 10, 1), s.PeriodStart);
    }

    [Fact]
    public async Task Les_lignes_d_un_autre_coach_ne_comptent_pas()
    {
        var a = _t.AddCoach();
        var b = _t.AddCoach();
        _t.AddUsage(b.CoachId, Utc(2026, 11, 2), 100);

        var q = _t.Quota();
        Assert.Equal(0, (await q.GetStatusAsync(a.CoachId)).Used);
        Assert.True(await q.TryConsumeAsync(a.CoachId, AiFeature.FoodMacros, "m"));
        Assert.False(await q.TryConsumeAsync(b.CoachId, AiFeature.FoodMacros, "m"));
    }

    [Fact]
    public async Task GetStatus_renvoie_used_limit_remaining_et_bornes_coherentes()
    {
        var coach = _t.AddCoach(2);
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 5), 12);

        var s = await _t.Quota().GetStatusAsync(coach.CoachId);

        Assert.Equal(12, s.Used);
        Assert.Equal(300, s.Limit);
        Assert.Equal(288, s.Remaining);
        Assert.Equal(Utc(2026, 11, 1), s.PeriodStart);
        Assert.Equal(Utc(2026, 12, 1), s.PeriodEnd);
    }

    [Fact]
    public async Task GetStatus_remaining_ne_descend_pas_sous_zero()
    {
        var coach = _t.AddCoach();
        _t.AddUsage(coach.CoachId, Utc(2026, 11, 5), 105); // depassement herite (ex. palier retrograde)

        var s = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(105, s.Used);
        Assert.Equal(0, s.Remaining);
    }

    [Fact]
    public async Task Periode_de_decembre_se_termine_au_1er_janvier_suivant()
    {
        var coach = _t.AddCoach();
        _t.Clock.Set(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
        var s = await _t.Quota().GetStatusAsync(coach.CoachId);
        Assert.Equal(Utc(2026, 12, 1), s.PeriodStart);
        Assert.Equal(Utc(2027, 1, 1), s.PeriodEnd);
    }

    [Fact]
    public async Task La_ligne_ecrite_porte_la_fonctionnalite_le_modele_tronque_l_heure_et_Success_true()
    {
        var coach = _t.AddCoach();
        var log = await _t.Quota().ConsumeAsync(coach.CoachId, AiFeature.ExerciseDetection, new string('x', 150));

        Assert.NotNull(log);
        var row = await _t.Db.AiUsageLogs.SingleAsync();
        Assert.Equal(AiFeature.ExerciseDetection, row.Feature);
        Assert.Equal(100, row.Model.Length);
        Assert.True(row.Success);
        Assert.Equal(TestDb.DefaultNow.UtcDateTime, row.CreatedAt);
    }
}
