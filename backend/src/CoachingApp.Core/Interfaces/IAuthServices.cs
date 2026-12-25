using CoachingApp.Core.DTOs;

namespace CoachingApp.Core.Interfaces;

public interface IAuthService
{
    Task<AuthResponse> RegisterCoachAsync(RegisterCoachRequest request);
    Task<AuthResponse> RegisterAdherentAsync(RegisterAdherentRequest request);
    Task<bool> SendVerificationCodeAsync(string emailOrPhone, string userType);
    Task<AuthResponse> VerifyAndLoginAsync(VerifyCodeRequest request);
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task<AuthResponse> RefreshTokenAsync(string refreshToken);
    Task<bool> RevokeTokenAsync(string refreshToken);

    /// <summary>Envoie un code de réinitialisation au coach s'il existe. Ne dit jamais si l'adresse est connue.</summary>
    Task RequestCoachPasswordResetAsync(string email);
    /// <summary>Vérifie le code et change le mot de passe ; ferme toutes les sessions du coach.</summary>
    Task ResetCoachPasswordAsync(ResetPasswordRequest request);

    /// <summary>Connexion Google d'un coach existant (aucune création de compte).</summary>
    Task<AuthResponse> GoogleLoginCoachAsync(string idToken);
    /// <summary>Inscription Google d'un coach ; refusée si un compte existe déjà.</summary>
    Task<AuthResponse> GoogleRegisterCoachAsync(GoogleRegisterCoachRequest request);
    Task<AuthResponse> GoogleLoginAdherentAsync(string idToken);
    Task<AuthResponse> GoogleRegisterAdherentAsync(GoogleRegisterAdherentRequest request);
}

public interface IEmailService
{
    Task<bool> SendVerificationEmailAsync(string email, string code, string name);
    Task<bool> SendWelcomeEmailAsync(string email, string name);
    /// <summary>Bienvenue après une inscription Google : explique la connexion Google et le mot de passe facultatif.</summary>
    Task<bool> SendGoogleWelcomeEmailAsync(string email, string name);
    Task<bool> SendPasswordResetEmailAsync(string email, string code, string name);
    /// <summary>Invitation d'un adhérent par son coach (B-011).</summary>
    Task<bool> SendInvitationEmailAsync(string email, string firstName, string coachName, string url, string? message);
}

public interface ISmsService
{
    Task<bool> SendVerificationSmsAsync(string phoneNumber, string code);
}

public interface ITokenService
{
    string GenerateAccessToken(int userId, string userType, string email);
    string GenerateRefreshToken();
    bool ValidateToken(string token);
}

/// <summary>Identité lue dans un jeton Google vérifié (signature, émetteur, audience, expiration).</summary>
public record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name);

public interface IGoogleTokenValidator
{
    /// <summary>Faux tant que GoogleAuth:ClientId n'est pas configuré.</summary>
    bool IsConfigured { get; }
    /// <summary>Null si le jeton est invalide, expiré ou émis pour une autre application.</summary>
    Task<GoogleIdentity?> ValidateAsync(string idToken);
}

/// <summary>
/// Refus attendu d'un parcours d'authentification, avec un code stable que le site affiche
/// (ex. « no_account », « account_exists », « invalid_code ») et le statut HTTP à renvoyer.
/// </summary>
public sealed class AuthFlowException : Exception
{
    public string Code { get; }
    public int StatusCode { get; }

    public AuthFlowException(string code, int statusCode, string message) : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }
}
