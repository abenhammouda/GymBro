using CoachingApp.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Développement seulement, quand l'envoi SMTP n'est pas configuré : n'envoie rien et écrit les codes
/// dans la sortie de l'API (fenêtre Sortie de Visual Studio). Jamais enregistré hors de l'environnement Development.
/// </summary>
public class DevLogEmailService : IEmailService
{
    private readonly ILogger<DevLogEmailService> _logger;
    private readonly string _webUrl;

    public DevLogEmailService(IConfiguration configuration, ILogger<DevLogEmailService> logger)
    {
        _logger = logger;
        var webUrl = configuration["App:WebUrl"];
        _webUrl = string.IsNullOrWhiteSpace(webUrl) ? "http://localhost:5173" : webUrl.Trim().TrimEnd('/');
    }

    public Task<bool> SendVerificationEmailAsync(string email, string code, string name)
    {
        _logger.LogWarning("[DEV, e-mail non envoyé] Code de vérification pour {Email} : {Code}", email, code);
        return Task.FromResult(true);
    }

    public Task<bool> SendWelcomeEmailAsync(string email, string name)
    {
        _logger.LogWarning("[DEV, e-mail non envoyé] Bienvenue à {Email}", email);
        return Task.FromResult(true);
    }

    public Task<bool> SendGoogleWelcomeEmailAsync(string email, string name)
    {
        _logger.LogWarning("[DEV, e-mail non envoyé] Bienvenue (compte Google) à {Email}, mot de passe facultatif : {Url}", email, $"{_webUrl}/forgot-password");
        return Task.FromResult(true);
    }

    public Task<bool> SendInvitationEmailAsync(string email, string firstName, string coachName, string url, string? message)
    {
        _logger.LogWarning("[DEV, e-mail non envoyé] Invitation de {Coach} pour {Email} : {Url}", coachName, email, url);
        return Task.FromResult(true);
    }

    public Task<bool> SendPasswordResetEmailAsync(string email, string code, string name)
    {
        _logger.LogWarning("[DEV, e-mail non envoyé] Code de réinitialisation pour {Email} : {Code}", email, code);
        return Task.FromResult(true);
    }
}
