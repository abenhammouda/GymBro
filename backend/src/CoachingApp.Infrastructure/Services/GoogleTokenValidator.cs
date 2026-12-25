using CoachingApp.Core.Interfaces;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Vérifie un ID token Google (signature avec les clés publiques de Google, émetteur, expiration,
/// et audience = notre identifiant client OAuth). Gratuit : aucun appel payant, aucune clé secrète.
/// </summary>
public class GoogleTokenValidator : IGoogleTokenValidator
{
    private readonly string _clientId;
    private readonly ILogger<GoogleTokenValidator> _logger;

    public GoogleTokenValidator(IConfiguration config, ILogger<GoogleTokenValidator> logger)
    {
        _clientId = config["GoogleAuth:ClientId"] ?? string.Empty;
        _logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_clientId);

    public async Task<GoogleIdentity?> ValidateAsync(string idToken)
    {
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { _clientId } });
            return new GoogleIdentity(payload.Subject, payload.Email ?? string.Empty, payload.EmailVerified, payload.Name);
        }
        catch (InvalidJwtException ex)
        {
            _logger.LogWarning("Rejected Google ID token: {Reason}", ex.Message);
            return null;
        }
    }
}
