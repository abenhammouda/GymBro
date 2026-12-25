using System.Text.Json;
using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Interfaces;

namespace CoachingApp.Tests;

/// <summary>B-008 : inscription et connexion Google des coachs.</summary>
public class GoogleAuthTests : IDisposable
{
    private readonly TestDb _t = new();
    private readonly FakeEmailService _email = new();
    private readonly FakeGoogleValidator _google = new();
    public void Dispose() => _t.Dispose();

    public GoogleAuthTests()
    {
        _google.Tokens["sami"] = new GoogleIdentity("g-sami", "sami@gmail.com", true, "Sami Ben Ali");
        _google.Tokens["unverified"] = new GoogleIdentity("g-x", "x@gmail.com", false, "X");
    }

    private Core.Interfaces.IAuthService Auth() => AuthTestFactory.Build(_t, _email, _google);

    private Task<AuthResponse> Register(string token = "sami", string name = "Sami Ben Ali", string? phone = null) =>
        Auth().GoogleRegisterCoachAsync(new GoogleRegisterCoachRequest { IdToken = token, Name = name, PhoneNumber = phone, Specialization = "Musculation" });

    [Fact]
    public async Task Inscription_cree_un_coach_verifie_sans_mot_de_passe_et_connecte()
    {
        var r = await Register();

        Assert.False(string.IsNullOrEmpty(r.AccessToken));
        var coach = Assert.Single(_t.Db.Coaches.Where(c => c.Email == "sami@gmail.com"));
        Assert.Equal("g-sami", coach.GoogleSubject);
        Assert.True(coach.IsEmailVerified);
        Assert.Equal(string.Empty, coach.PasswordHash);
        Assert.Equal("Musculation", coach.Specialization);
    }

    [Fact]
    public async Task Inscription_envoie_un_seul_email_de_bienvenue()
    {
        await Register();
        await Assert.ThrowsAsync<AuthFlowException>(() => Register()); // compte existant : pas de second e-mail
        await Auth().GoogleLoginCoachAsync("sami");                    // connexion : pas d'e-mail

        Assert.Equal(("sami@gmail.com", "Sami Ben Ali"), Assert.Single(_email.GoogleWelcomes));
    }

    [Fact]
    public async Task Email_de_bienvenue_en_echec_n_empeche_pas_l_inscription()
    {
        _email.FailWelcome = true;
        var r = await Register();

        Assert.False(string.IsNullOrEmpty(r.AccessToken));
        Assert.Single(_t.Db.Coaches.Where(c => c.Email == "sami@gmail.com"));
    }

    [Fact]
    public async Task Compte_Google_peut_definir_un_mot_de_passe_puis_se_connecter_des_deux_facons()
    {
        await Register();
        await Auth().RequestCoachPasswordResetAsync("sami@gmail.com");
        await Auth().ResetCoachPasswordAsync(new ResetPasswordRequest
        {
            Email = "sami@gmail.com", Code = Assert.Single(_email.ResetCodes).Code, NewPassword = "Test-valeur-1"
        });

        var byPassword = await Auth().LoginAsync(new LoginRequest { EmailOrPhone = "sami@gmail.com", Password = "Test-valeur-1", UserType = "Coach" });
        Assert.False(string.IsNullOrEmpty(byPassword.AccessToken));
        Assert.False(string.IsNullOrEmpty((await Auth().GoogleLoginCoachAsync("sami")).AccessToken));
    }

    [Fact]
    public async Task Inscription_refusee_si_le_compte_existe()
    {
        await Register();
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Register());
        Assert.Equal("account_exists", ex.Code);
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task Connexion_sans_compte_ne_cree_rien()
    {
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Auth().GoogleLoginCoachAsync("sami"));
        Assert.Equal("no_account", ex.Code);
        Assert.Empty(_t.Db.Coaches.Where(c => c.Email == "sami@gmail.com"));
    }

    [Fact]
    public async Task Connexion_rattache_un_compte_existant_avec_la_meme_adresse()
    {
        _t.Db.Coaches.Add(new Coach { Name = "Sami", Email = "sami@gmail.com", PasswordHash = "x" });
        _t.Db.SaveChanges();

        var r = await Auth().GoogleLoginCoachAsync("sami");

        Assert.False(string.IsNullOrEmpty(r.AccessToken));
        Assert.Equal("g-sami", _t.Db.Coaches.Single(c => c.Email == "sami@gmail.com").GoogleSubject);
    }

    [Fact]
    public async Task Adresse_Google_non_verifiee_refusee()
    {
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Register("unverified"));
        Assert.Equal("email_not_verified", ex.Code);
        Assert.Empty(_t.Db.Coaches.Where(c => c.Email == "x@gmail.com"));
    }

    [Fact]
    public async Task Jeton_invalide_refuse()
    {
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Auth().GoogleLoginCoachAsync("faux-jeton"));
        Assert.Equal("invalid_google_token", ex.Code);
    }

    [Fact]
    public async Task Google_non_configure_renvoie_503()
    {
        _google.IsConfigured = false;
        var ex = await Assert.ThrowsAsync<AuthFlowException>(() => Auth().GoogleLoginCoachAsync("sami"));
        Assert.Equal(503, ex.StatusCode);
    }

    [Fact]
    public async Task Un_compte_Google_ne_peut_pas_se_connecter_par_mot_de_passe_vide()
    {
        await Register();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Auth().LoginAsync(new LoginRequest { EmailOrPhone = "sami@gmail.com", Password = "", UserType = "Coach" }));
    }

    [Fact]
    public async Task La_reponse_ne_contient_ni_hash_ni_code()
    {
        var r = await Register();
        var json = JsonSerializer.Serialize(r.User);
        Assert.DoesNotContain("PasswordHash", json);
        Assert.DoesNotContain("GoogleSubject", json);
        Assert.DoesNotContain("PasswordReset", json);
        Assert.DoesNotContain("VerificationCode", json);
    }
}
