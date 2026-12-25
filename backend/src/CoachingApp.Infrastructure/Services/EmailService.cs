using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using CoachingApp.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

/// <summary>
/// Envoi des e-mails par SMTP (STARTTLS, port 587). Le fournisseur se change par configuration seulement :
/// section « Smtp » (Host, Port, Username, Password, FromEmail, FromName). Gmail en test, Brevo prévu en ligne.
/// </summary>
public class EmailService : IEmailService
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(15);

    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Smtp:Host"])
        && !string.IsNullOrWhiteSpace(configuration["Smtp:Username"])
        && !string.IsNullOrWhiteSpace(configuration["Smtp:Password"]);

    public Task<bool> SendVerificationEmailAsync(string email, string code, string name) =>
        SendAsync(email, name, "Code de vérification - CoachFlow",
            $@"<h2 style='color: #333;'>Bienvenue {Html(name)},</h2>
               <p>Votre code de vérification est :</p>
               {CodeBlock(code)}
               <p style='color: #666;'>Ce code expire dans 10 minutes.</p>
               <p style='color: #666; font-size: 12px;'>Si vous n'avez pas demandé ce code, ignorez cet e-mail.</p>",
            $"Bonjour {name},\n\nVotre code de vérification est : {code}\n\nCe code expire dans 10 minutes.");

    public Task<bool> SendWelcomeEmailAsync(string email, string name) =>
        SendAsync(email, name, "Bienvenue sur CoachFlow",
            $@"<h2 style='color: #333;'>Bienvenue {Html(name)},</h2>
               <p>Votre compte a été créé avec succès.</p>
               <p>Vous pouvez maintenant vous connecter et commencer votre parcours de coaching.</p>
               <p style='margin-top: 30px;'>À bientôt,<br>L'équipe CoachFlow</p>",
            $"Bienvenue {name},\n\nVotre compte a été créé avec succès.\n\nÀ bientôt,\nL'équipe CoachFlow");

    public Task<bool> SendGoogleWelcomeEmailAsync(string email, string name)
    {
        // Sans App:WebUrl, l'e-mail part quand même, sans lien.
        var webUrl = _configuration["App:WebUrl"]?.Trim().TrimEnd('/');
        var passwordUrl = string.IsNullOrEmpty(webUrl) ? null : $"{webUrl}/forgot-password";
        const string noLink = "utilisez « Mot de passe oublié » sur la page de connexion.";
        var passwordHtml = passwordUrl == null ? noLink : $"<a href='{Html(passwordUrl)}'>créez-le ici</a>.";
        var passwordText = passwordUrl == null ? noLink : $"créez-le ici : {passwordUrl}";

        return SendAsync(email, name, "Bienvenue sur CoachFlow",
            $@"<h2 style='color: #333;'>Bienvenue {Html(name)},</h2>
               <p>Votre compte coach CoachFlow est créé.</p>
               <p>Vous vous connectez avec Google : vous n'avez pas de mot de passe à retenir.</p>
               <p>Si vous voulez aussi vous connecter avec un mot de passe, {passwordHtml}</p>
               <p style='margin-top: 30px;'>À bientôt,<br>L'équipe CoachFlow</p>",
            $"Bienvenue {name},\n\nVotre compte coach CoachFlow est créé.\n\nVous vous connectez avec Google : vous n'avez pas de mot de passe à retenir.\nSi vous voulez aussi vous connecter avec un mot de passe, {passwordText}\n\nÀ bientôt,\nL'équipe CoachFlow");
    }

    public Task<bool> SendPasswordResetEmailAsync(string email, string code, string name) =>
        SendAsync(email, name, "Réinitialisation de votre mot de passe - CoachFlow",
            $@"<h2 style='color: #333;'>Bonjour {Html(name)},</h2>
               <p>Voici votre code pour choisir un nouveau mot de passe :</p>
               {CodeBlock(code)}
               <p style='color: #666;'>Ce code expire dans 10 minutes.</p>
               <p style='color: #666; font-size: 12px;'>Si vous n'avez rien demandé, ignorez cet e-mail : votre mot de passe ne change pas.</p>",
            $"Bonjour {name},\n\nVotre code pour choisir un nouveau mot de passe : {code}\n\nCe code expire dans 10 minutes. Si vous n'avez rien demandé, ignorez cet e-mail.");

    public Task<bool> SendInvitationEmailAsync(string email, string firstName, string coachName, string url, string? message)
    {
        // Pas de retour à la ligne dans l'objet, quel que soit le nom saisi par le coach.
        var subject = $"{coachName.ReplaceLineEndings(" ")} t'invite sur CoachFlow";
        var quote = message == null ? "" : $"<p style='padding: 12px 16px; background-color: #f4f4f4; border-radius: 8px;'>« {Html(message)} »</p>";
        return SendAsync(email, firstName, subject,
            $@"<h2 style='color: #333;'>{Html(firstName)}, ton coach t'attend</h2>
               <p>{Html(coachName)} t'invite à suivre ton programme sur CoachFlow.</p>
               {quote}
               <p style='margin: 28px 0;'><a href='{Html(url)}' style='background-color: #2f6fb7; color: #ffffff; padding: 14px 24px; border-radius: 8px; text-decoration: none; font-weight: bold;'>Voir l'invitation</a></p>
               <p style='color: #666;'>Ce lien est valable 7 jours et ne sert qu'une fois. Rien ne démarre sans ton accord.</p>
               <p style='color: #666; font-size: 12px;'>Si tu ne connais pas cette personne, ignore cet e-mail.</p>",
            $"{firstName}, ton coach t'attend\n\n{coachName} t'invite à suivre ton programme sur CoachFlow.\n\n{(message == null ? "" : $"« {message} »\n\n")}Voir l'invitation : {url}\n\nCe lien est valable 7 jours et ne sert qu'une fois. Rien ne démarre sans ton accord.\nSi tu ne connais pas cette personne, ignore cet e-mail.");
    }

    private static string Html(string value) => WebUtility.HtmlEncode(value);

    private static string CodeBlock(string code) =>
        $"<div style='background-color: #f4f4f4; padding: 20px; text-align: center; font-size: 32px; font-weight: bold; letter-spacing: 5px; margin: 20px 0;'>{Html(code)}</div>";

    /// <summary>Un échec est journalisé et renvoie false : il ne doit jamais faire échouer une inscription.</summary>
    private async Task<bool> SendAsync(string email, string name, string subject, string htmlBody, string textBody)
    {
        if (!IsConfigured(_configuration))
        {
            _logger.LogError("Email « {Subject} » not sent: Smtp:Host, Smtp:Username or Smtp:Password is missing", subject);
            return false;
        }

        try
        {
            var host = _configuration["Smtp:Host"]!.Trim();
            var username = _configuration["Smtp:Username"]!.Trim();
            var password = _configuration["Smtp:Password"]!.Trim();
            // Google affiche le mot de passe d'application en 4 groupes séparés par des espaces.
            if (host.Equals("smtp.gmail.com", StringComparison.OrdinalIgnoreCase))
                password = password.Replace(" ", string.Empty);

            var fromEmail = _configuration["Smtp:FromEmail"];
            var fromName = _configuration["Smtp:FromName"];

            using var message = new MailMessage
            {
                From = new MailAddress(
                    string.IsNullOrWhiteSpace(fromEmail) ? username : fromEmail.Trim(),
                    string.IsNullOrWhiteSpace(fromName) ? "CoachFlow" : fromName.Trim(), Encoding.UTF8),
                Subject = subject,
                SubjectEncoding = Encoding.UTF8,
                Body = textBody,
                BodyEncoding = Encoding.UTF8
            };
            message.To.Add(new MailAddress(email, name, Encoding.UTF8));
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                $"<html><body style='font-family: Arial, sans-serif;'><div style='max-width: 600px; margin: 0 auto; padding: 20px;'>{htmlBody}</div></body></html>",
                Encoding.UTF8, MediaTypeNames.Text.Html));

            using var client = new SmtpClient(host, _configuration.GetValue("Smtp:Port", 587))
            {
                EnableSsl = _configuration.GetValue("Smtp:EnableSsl", true),
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(username, password)
            };
            using var timeout = new CancellationTokenSource(SendTimeout);
            await client.SendMailAsync(message, timeout.Token);

            _logger.LogInformation("Email « {Subject} » sent to {Email}", subject, email);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending email « {Subject} » to {Email}", subject, email);
            return false;
        }
    }
}
