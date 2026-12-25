using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Enums;
using CoachingApp.Core.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CoachingApp.Tests;

/// <summary>B-007 : mot de passe oublié des coachs.</summary>
public class PasswordResetTests : IDisposable
{
    private readonly TestDb _t = new();
    private readonly FakeEmailService _email = new();
    public void Dispose() => _t.Dispose();

    private Coach AddCoach(string email = "sami@test.local", string password = "ancien-mdp")
    {
        var coach = new Coach { Name = "Sami", Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, 4), IsEmailVerified = true };
        _t.Db.Coaches.Add(coach);
        _t.Db.SaveChanges();
        return coach;
    }

    private Task Reset(string code, string pwd = "nouveau-mdp", string email = "sami@test.local") =>
        AuthTestFactory.Build(_t, _email).ResetCoachPasswordAsync(new ResetPasswordRequest { Email = email, Code = code, NewPassword = pwd });

    [Fact]
    public async Task Le_code_recu_permet_de_changer_le_mot_de_passe_et_de_se_connecter()
    {
        AddCoach();
        var auth = AuthTestFactory.Build(_t, _email);

        await auth.RequestCoachPasswordResetAsync("sami@test.local");
        var code = Assert.Single(_email.ResetCodes).Code;
        Assert.Matches("^[0-9]{6}$", code);

        await Reset(code);

        var login = await auth.LoginAsync(new LoginRequest { EmailOrPhone = "sami@test.local", Password = "nouveau-mdp", UserType = "Coach" });
        Assert.False(string.IsNullOrEmpty(login.AccessToken));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            auth.LoginAsync(new LoginRequest { EmailOrPhone = "sami@test.local", Password = "ancien-mdp", UserType = "Coach" }));
    }

    [Fact]
    public async Task Le_code_n_est_pas_stocke_en_clair()
    {
        var coach = AddCoach();
        await AuthTestFactory.Build(_t, _email).RequestCoachPasswordResetAsync("sami@test.local");
        var code = _email.ResetCodes[0].Code;

        await _t.Db.Entry(coach).ReloadAsync();
        Assert.NotNull(coach.PasswordResetCodeHash);
        Assert.DoesNotContain(code, coach.PasswordResetCodeHash);
        Assert.Null(coach.VerificationCode); // le code de vérification de compte n'est pas touché
    }

    [Fact]
    public async Task Adresse_inconnue_aucun_envoi_et_aucune_erreur()
    {
        await AuthTestFactory.Build(_t, _email).RequestCoachPasswordResetAsync("inconnu@test.local");
        Assert.Empty(_email.ResetCodes);
    }

    [Fact]
    public async Task Pas_de_second_envoi_dans_la_minute()
    {
        AddCoach();
        var auth = AuthTestFactory.Build(_t, _email);
        await auth.RequestCoachPasswordResetAsync("sami@test.local");
        await auth.RequestCoachPasswordResetAsync("sami@test.local");
        Assert.Single(_email.ResetCodes);
    }

    [Fact]
    public async Task Cinq_mauvais_codes_bloquent_meme_le_bon()
    {
        AddCoach();
        await AuthTestFactory.Build(_t, _email).RequestCoachPasswordResetAsync("sami@test.local");
        var good = _email.ResetCodes[0].Code;
        var bad = good == "123456" ? "654321" : "123456";

        for (var i = 0; i < 5; i++)
        {
            var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Reset(bad));
            Assert.Equal("invalid_code", ex.Code);
        }
        var last = await Assert.ThrowsAsync<AuthFlowException>(() => Reset(good));
        Assert.Equal("invalid_code", last.Code); // code effacé après 5 échecs
    }

    [Fact]
    public async Task Code_expire_refuse()
    {
        var coach = AddCoach();
        await AuthTestFactory.Build(_t, _email).RequestCoachPasswordResetAsync("sami@test.local");
        coach.PasswordResetExpiry = DateTime.UtcNow.AddMinutes(-1);
        _t.Db.SaveChanges();

        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Reset(_email.ResetCodes[0].Code));
        Assert.Equal("code_expired", ex.Code);
    }

    [Fact]
    public async Task Mot_de_passe_trop_court_refuse()
    {
        AddCoach();
        await AuthTestFactory.Build(_t, _email).RequestCoachPasswordResetAsync("sami@test.local");
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Reset(_email.ResetCodes[0].Code, "court"));
        Assert.Equal("weak_password", ex.Code);
    }

    [Fact]
    public async Task Le_changement_ferme_toutes_les_sessions_du_coach()
    {
        var coach = AddCoach();
        var auth = AuthTestFactory.Build(_t, _email);
        await auth.LoginAsync(new LoginRequest { EmailOrPhone = "sami@test.local", Password = "ancien-mdp", UserType = "Coach" });
        await auth.LoginAsync(new LoginRequest { EmailOrPhone = "sami@test.local", Password = "ancien-mdp", UserType = "Coach" });

        await auth.RequestCoachPasswordResetAsync("sami@test.local");
        await Reset(_email.ResetCodes[0].Code);

        var tokens = await _t.Db.RefreshTokens.Where(r => r.UserId == coach.CoachId && r.UserType == SenderType.Coach).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.All(tokens, r => Assert.True(r.IsRevoked));
    }
}
