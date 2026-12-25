using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using CoachingApp.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachingApp.Tests;

/// <summary>Envoi SMTP contre un faux serveur local : aucun e-mail réel.</summary>
public class EmailServiceTests
{
    private static EmailService Build(int port, string? webUrl = "http://web.test/", string? password = "secret-de-test") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Smtp:Host"] = "127.0.0.1",
            ["Smtp:Port"] = port.ToString(),
            ["Smtp:Username"] = "expediteur@example.com",
            ["Smtp:Password"] = password,
            ["Smtp:EnableSsl"] = "false",
            ["App:WebUrl"] = webUrl
        }).Build(), NullLogger<EmailService>.Instance);

    [Fact]
    public async Task Code_de_reinitialisation_envoye_au_destinataire()
    {
        using var smtp = new FakeSmtpServer();
        Assert.True(await Build(smtp.Port).SendPasswordResetEmailAsync("sami@example.com", "123456", "Sami"));

        var mail = await smtp.Received;
        Assert.Contains("RCPT TO:<sami@example.com>", mail.Commands);
        Assert.Contains("MAIL FROM:<expediteur@example.com>", mail.Commands);
        Assert.Contains("123456", mail.Text);
    }

    [Fact]
    public async Task Bienvenue_Google_contient_le_lien_et_echappe_le_nom()
    {
        using var smtp = new FakeSmtpServer();
        Assert.True(await Build(smtp.Port).SendGoogleWelcomeEmailAsync("sami@example.com", "Sami <b>x</b>"));

        var mail = await smtp.Received;
        Assert.Contains("href='http://web.test/forgot-password'", mail.Text);
        Assert.Contains("Sami &lt;b&gt;x&lt;/b&gt;", mail.Text);
    }

    [Fact]
    public async Task Bienvenue_Google_sans_adresse_du_site_part_sans_lien()
    {
        using var smtp = new FakeSmtpServer();
        Assert.True(await Build(smtp.Port, webUrl: "").SendGoogleWelcomeEmailAsync("sami@example.com", "Sami"));
        Assert.DoesNotContain("href", (await smtp.Received).Text);
    }

    [Fact]
    public async Task Serveur_injoignable_renvoie_false_sans_exception()
    {
        int port;
        using (var smtp = new FakeSmtpServer()) port = smtp.Port; // port libéré : plus personne n'écoute
        Assert.False(await Build(port).SendVerificationEmailAsync("sami@example.com", "123456", "Sami"));
    }

    [Fact]
    public async Task Sans_mot_de_passe_rien_n_est_envoye()
    {
        using var smtp = new FakeSmtpServer();
        Assert.False(await Build(smtp.Port, password: "").SendVerificationEmailAsync("sami@example.com", "123456", "Sami"));
        Assert.False(smtp.Received.IsCompleted);
    }

    private sealed record ReceivedMail(List<string> Commands, string Text);

    private sealed class FakeSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        public int Port { get; }
        public Task<ReceivedMail> Received { get; }

        public FakeSmtpServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Received = Task.Run(ServeAsync);
        }

        private async Task<ReceivedMail> ServeAsync()
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
            var commands = new List<string>();
            var data = new StringBuilder();

            await writer.WriteLineAsync("220 test");
            while (await reader.ReadLineAsync() is { } line)
            {
                commands.Add(line);
                if (line.StartsWith("EHLO")) { await writer.WriteLineAsync("250-test"); await writer.WriteLineAsync("250 AUTH LOGIN"); }
                else if (line.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("334 UGFzc3dvcmQ6");
                    await reader.ReadLineAsync();
                    await writer.WriteLineAsync("235 ok");
                }
                else if (line == "DATA")
                {
                    await writer.WriteLineAsync("354 go");
                    while (await reader.ReadLineAsync() is { } d && d != ".") data.Append(d).Append('\n');
                    await writer.WriteLineAsync("250 ok");
                    return new ReceivedMail(commands, Decode(data.ToString()));
                }
                else await writer.WriteLineAsync("250 ok");
            }
            throw new InvalidOperationException("Connexion fermée avant le message");
        }

        // Décode les parties en base64 et en quoted-printable.
        private static string Decode(string raw)
        {
            var text = new StringBuilder();
            foreach (var part in Regex.Split(raw, "^--.*$", RegexOptions.Multiline))
            {
                var split = part.IndexOf("\n\n", StringComparison.Ordinal);
                if (split < 0) continue;
                var body = part[split..];
                if (part[..split].Contains("base64", StringComparison.OrdinalIgnoreCase))
                    body = Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(body, @"\s", "")));
                else
                    body = Regex.Replace(body.Replace("=\n", ""), "=([0-9A-F]{2})", m => ((char)Convert.ToByte(m.Groups[1].Value, 16)).ToString());
                text.AppendLine(body);
            }
            return text.ToString();
        }

        public void Dispose() => _listener.Stop();
    }
}
