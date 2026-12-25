using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Repositories;
using CoachingApp.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>Garde les e-mails « envoyés » pour lire le code dans les tests.</summary>
public sealed class FakeEmailService : IEmailService
{
    public List<(string Email, string Code)> ResetCodes { get; } = new();
    public List<(string Email, string Name)> GoogleWelcomes { get; } = new();
    public bool FailWelcome { get; set; }
    public Task<bool> SendVerificationEmailAsync(string email, string code, string name) => Task.FromResult(true);
    public Task<bool> SendWelcomeEmailAsync(string email, string name) => Task.FromResult(true);
    public Task<bool> SendGoogleWelcomeEmailAsync(string email, string name)
    {
        if (FailWelcome) throw new InvalidOperationException("SMTP indisponible");
        GoogleWelcomes.Add((email, name));
        return Task.FromResult(true);
    }
    public List<(string Email, string Url, string? Message)> Invitations { get; } = new();
    public Task<bool> SendInvitationEmailAsync(string email, string firstName, string coachName, string url, string? message)
    {
        Invitations.Add((email, url, message));
        return Task.FromResult(true);
    }

    public Task<bool> SendPasswordResetEmailAsync(string email, string code, string name)
    {
        ResetCodes.Add((email, code));
        return Task.FromResult(true);
    }
}

public sealed class FakeSmsService : ISmsService
{
    public Task<bool> SendVerificationSmsAsync(string phoneNumber, string code) => Task.FromResult(true);
}

public sealed class FakeTokenService : ITokenService
{
    public string GenerateAccessToken(int userId, string userType, string email) => $"access-{userType}-{userId}";
    public string GenerateRefreshToken() => Guid.NewGuid().ToString("N");
    public bool ValidateToken(string token) => true;
}

/// <summary>Faux vérificateur Google : jetons connus → identité, le reste → invalide. Aucun réseau.</summary>
public sealed class FakeGoogleValidator : IGoogleTokenValidator
{
    public bool IsConfigured { get; set; } = true;
    public Dictionary<string, GoogleIdentity> Tokens { get; } = new();
    public Task<GoogleIdentity?> ValidateAsync(string idToken) =>
        Task.FromResult(Tokens.TryGetValue(idToken, out var id) ? id : null);
}

public static class AuthTestFactory
{
    public static AuthService Build(TestDb t, FakeEmailService email, FakeGoogleValidator? google = null) => new(
        new CoachRepository(t.Db),
        new AdherentRepository(t.Db),
        t.Db,
        new FakeTokenService(),
        email,
        new FakeSmsService(),
        google ?? new FakeGoogleValidator(),
        NullLogger<AuthService>.Instance);
}
