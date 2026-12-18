using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Xml.Linq;
using Timeline.Models;

namespace Timeline.Services;

public record ServerGuess(string ImapHost, int ImapPort, string PopHost, int PopPort, string SmtpHost, int SmtpPort, MailSecurity SmtpSecurity, string Source, string? Warning);

/// <summary>Trouve les serveurs d'un compte à partir de l'adresse : fournisseurs connus, puis annuaire public de Thunderbird, puis devinette.</summary>
public static class ServerDetect
{
    private const string AppPasswordNote = "Gmail : utilisez un « mot de passe d'application » (Compte Google › Sécurité › Validation en deux étapes › Mots de passe des applications).";
    private const string OAuthNote = "Microsoft n'accepte plus le simple mot de passe pour ce type de compte : la connexion par la page Microsoft (OAuth) arrive dans une prochaine version.";

    private static readonly Dictionary<string, ServerGuess> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gmail.com"] = new("imap.gmail.com", 993, "pop.gmail.com", 995, "smtp.gmail.com", 465, MailSecurity.Ssl, "Gmail", AppPasswordNote),
        ["googlemail.com"] = new("imap.gmail.com", 993, "pop.gmail.com", 995, "smtp.gmail.com", 465, MailSecurity.Ssl, "Gmail", AppPasswordNote),
        ["outlook.com"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["outlook.fr"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["hotmail.com"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["hotmail.fr"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["live.fr"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["live.com"] = new("outlook.office365.com", 993, "outlook.office365.com", 995, "smtp-mail.outlook.com", 587, MailSecurity.StartTls, "Outlook.com", OAuthNote),
        ["orange.fr"] = new("imap.orange.fr", 993, "pop.orange.fr", 995, "smtp.orange.fr", 465, MailSecurity.Ssl, "Orange", null),
        ["wanadoo.fr"] = new("imap.orange.fr", 993, "pop.orange.fr", 995, "smtp.orange.fr", 465, MailSecurity.Ssl, "Orange", null),
        ["free.fr"] = new("imap.free.fr", 993, "pop.free.fr", 995, "smtp.free.fr", 465, MailSecurity.Ssl, "Free", null),
        ["sfr.fr"] = new("imap.sfr.fr", 993, "pop.sfr.fr", 995, "smtp.sfr.fr", 465, MailSecurity.Ssl, "SFR", null),
        ["neuf.fr"] = new("imap.sfr.fr", 993, "pop.sfr.fr", 995, "smtp.sfr.fr", 465, MailSecurity.Ssl, "SFR", null),
        ["laposte.net"] = new("imap.laposte.net", 993, "pop.laposte.net", 995, "smtp.laposte.net", 465, MailSecurity.Ssl, "La Poste", null),
        ["yahoo.fr"] = new("imap.mail.yahoo.com", 993, "pop.mail.yahoo.com", 995, "smtp.mail.yahoo.com", 465, MailSecurity.Ssl, "Yahoo", "Yahoo demande un mot de passe d'application."),
        ["yahoo.com"] = new("imap.mail.yahoo.com", 993, "pop.mail.yahoo.com", 995, "smtp.mail.yahoo.com", 465, MailSecurity.Ssl, "Yahoo", "Yahoo demande un mot de passe d'application."),
        ["icloud.com"] = new("imap.mail.me.com", 993, "", 0, "smtp.mail.me.com", 587, MailSecurity.StartTls, "iCloud", "iCloud demande un mot de passe pour app (identifiant Apple › Sécurité). Pas de POP chez iCloud."),
        ["me.com"] = new("imap.mail.me.com", 993, "", 0, "smtp.mail.me.com", 587, MailSecurity.StartTls, "iCloud", "iCloud demande un mot de passe pour app. Pas de POP chez iCloud."),
        ["gmx.fr"] = new("imap.gmx.com", 993, "pop.gmx.com", 995, "mail.gmx.com", 465, MailSecurity.Ssl, "GMX", null),
    };

    public static string Domain(string email)
    {
        var at = email.LastIndexOf('@');
        return at < 0 ? "" : email[(at + 1)..].Trim().ToLowerInvariant();
    }

    public static async Task<ServerGuess> GuessAsync(string email)
    {
        var domain = Domain(email);
        if (domain.Length == 0) return Fallback("exemple.fr");
        if (Known.TryGetValue(domain, out var k)) return k;
        var fromIspdb = await FromThunderbirdAsync(domain);
        return fromIspdb ?? Fallback(domain);
    }

    private static ServerGuess Fallback(string domain) =>
        new("imap." + domain, 993, "pop." + domain, 995, "smtp." + domain, 465, MailSecurity.Ssl, "Devinés d'après le nom de domaine",
            "Vérifiez ces serveurs auprès de votre hébergeur (OVH : ssl0.ovh.net, ports 993, 995 et 465).");

    /// <summary>Annuaire public des réglages de messagerie maintenu par Thunderbird (aucune donnée personnelle envoyée, seulement le nom de domaine).</summary>
    private static async Task<ServerGuess?> FromThunderbirdAsync(string domain)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            var xml = await http.GetStringAsync("https://autoconfig.thunderbird.net/v1.1/" + Uri.EscapeDataString(domain));
            var doc = XDocument.Parse(xml);
            var incoming = doc.Descendants("incomingServer").ToList();
            var imap = incoming.FirstOrDefault(e => (string?)e.Attribute("type") == "imap");
            var pop = incoming.FirstOrDefault(e => (string?)e.Attribute("type") == "pop3");
            var smtp = doc.Descendants("outgoingServer").FirstOrDefault(e => (string?)e.Attribute("type") == "smtp");
            if (imap == null && pop == null) return null;
            static int Port(XElement? e, int d) => int.TryParse((string?)e?.Element("port"), out var p) ? p : d;
            static string Host(XElement? e) => (string?)e?.Element("hostname") ?? "";
            var smtpSec = ((string?)smtp?.Element("socketType"))?.ToUpperInvariant() == "STARTTLS" ? MailSecurity.StartTls : MailSecurity.Ssl;
            return new ServerGuess(Host(imap), Port(imap, 993), Host(pop), Port(pop, 995), Host(smtp), Port(smtp, 465), smtpSec,
                "Annuaire Thunderbird", null);
        }
        catch
        {
            return null;
        }
    }
}
