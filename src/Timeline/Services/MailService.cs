using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Pop3;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>Connexion réelle aux serveurs (IMAP, POP3, SMTP) avec MailKit. Les certificats des serveurs sont toujours vérifiés.</summary>
public static class MailService
{
    public static SecureSocketOptions Map(MailSecurity s) => s switch
    {
        MailSecurity.Ssl => SecureSocketOptions.SslOnConnect,
        MailSecurity.StartTls => SecureSocketOptions.StartTls,
        _ => SecureSocketOptions.None,
    };

    private static string Login(MailAccount a) => string.IsNullOrWhiteSpace(a.UserName) ? a.Email : a.UserName;

    /// <summary>Teste la réception puis l'envoi. Renvoie une ligne lisible par étape.</summary>
    public static async Task<(bool Ok, List<string> Lines)> TestAsync(MailAccount a, string password, CancellationToken ct = default)
    {
        var lines = new List<string>();
        var ok = true;
        try
        {
            if (a.IncomingKind == IncomingKind.Imap)
            {
                using var imap = new ImapClient { Timeout = 15000 };
                await imap.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
                lines.Add("✔ Serveur IMAP joint" + (imap.IsSecure ? " (connexion chiffrée, certificat vérifié)" : " — ATTENTION : connexion NON chiffrée"));
                await imap.AuthenticateAsync(Login(a), password, ct);
                lines.Add("✔ Identifiant et mot de passe acceptés");
                var inbox = imap.Inbox;
                await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
                lines.Add("✔ Boîte de réception : " + inbox.Count + " message(s)");
                await imap.DisconnectAsync(true, ct);
            }
            else
            {
                using var pop = new Pop3Client { Timeout = 15000 };
                await pop.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
                lines.Add("✔ Serveur POP joint" + (pop.IsSecure ? " (connexion chiffrée, certificat vérifié)" : " — ATTENTION : connexion NON chiffrée"));
                await pop.AuthenticateAsync(Login(a), password, ct);
                lines.Add("✔ Identifiant et mot de passe acceptés");
                lines.Add("✔ " + pop.Count + " message(s) sur le serveur");
                await pop.DisconnectAsync(true, ct);
            }
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add("✖ Réception : " + Explain(ex));
        }

        try
        {
            using var smtp = new SmtpClient { Timeout = 15000 };
            await smtp.ConnectAsync(a.SmtpHost, a.SmtpPort, Map(a.SmtpSecurity), ct);
            lines.Add("✔ Serveur d'envoi SMTP joint" + (smtp.IsSecure ? " (connexion chiffrée)" : " — ATTENTION : connexion NON chiffrée"));
            if (smtp.Capabilities.HasFlag(SmtpCapabilities.Authentication))
            {
                await smtp.AuthenticateAsync(Login(a), password, ct);
                lines.Add("✔ Envoi autorisé");
            }
            await smtp.DisconnectAsync(true, ct);
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add("✖ Envoi : " + Explain(ex));
        }
        return (ok, lines);
    }

    public static string Explain(Exception ex) => ex switch
    {
        AuthenticationException => "identifiant ou mot de passe refusé (Gmail, Yahoo, iCloud : mot de passe d'application obligatoire).",
        SslHandshakeException => "le certificat du serveur n'est pas valide : connexion refusée pour vous protéger.",
        System.Net.Sockets.SocketException => "serveur introuvable ou port fermé. Vérifiez le nom du serveur et le port.",
        OperationCanceledException or TimeoutException => "le serveur ne répond pas (délai dépassé).",
        _ => ex.Message,
    };

    /// <summary>Relève les derniers messages de la boîte de réception.</summary>
    public static async Task<List<Mail>> FetchAsync(MailAccount a, string password, int max = 40, CancellationToken ct = default)
    {
        var result = new List<Mail>();
        IBrush brush = a.Brush;
        if (a.IncomingKind == IncomingKind.Imap)
        {
            using var imap = new ImapClient { Timeout = 30000 };
            await imap.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
            await imap.AuthenticateAsync(Login(a), password, ct);
            var inbox = imap.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            var start = Math.Max(0, inbox.Count - max);
            if (inbox.Count > 0)
            {
                var items = await inbox.FetchAsync(start, -1, new FetchRequest(MessageSummaryItems.Envelope | MessageSummaryItems.Flags | MessageSummaryItems.UniqueId), ct);
                foreach (var s in items.Reverse())
                {
                    var msg = await inbox.GetMessageAsync(s.UniqueId, ct);
                    result.Add(ToMail(msg, a, brush, !(s.Flags?.HasFlag(MessageFlags.Seen) ?? false)));
                }
            }
            await imap.DisconnectAsync(true, ct);
        }
        else
        {
            using var pop = new Pop3Client { Timeout = 30000 };
            await pop.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
            await pop.AuthenticateAsync(Login(a), password, ct);
            var count = pop.Count;
            for (var i = count - 1; i >= Math.Max(0, count - max); i--)
            {
                var msg = await pop.GetMessageAsync(i, ct);
                result.Add(ToMail(msg, a, brush, true));
            }
            await pop.DisconnectAsync(true, ct);
        }
        return result;
    }

    private static Mail ToMail(MimeMessage m, MailAccount a, IBrush brush, bool unread)
    {
        var from = m.From.Mailboxes.FirstOrDefault();
        var att = m.Attachments.OfType<MimePart>().FirstOrDefault()?.FileName;
        var date = m.Date.LocalDateTime;
        return new Mail
        {
            Id = string.IsNullOrEmpty(m.MessageId) ? Guid.NewGuid().ToString("N") : m.MessageId,
            From = string.IsNullOrWhiteSpace(from?.Name) ? from?.Address ?? "(inconnu)" : from!.Name,
            FromEmail = from?.Address ?? "",
            Organization = from?.Domain ?? "",
            Account = a.Name,
            AccountBrush = brush,
            Subject = string.IsNullOrWhiteSpace(m.Subject) ? "(sans objet)" : m.Subject,
            Body = (m.TextBody ?? StripHtml(m.HtmlBody ?? "")).Trim(),
            Time = date.Date == DateTime.Today ? date.ToString("HH:mm") : date.ToString("dd/MM"),
            Attachment = att,
            Unread = unread,
        };
    }

    private static string StripHtml(string html)
    {
        var noTags = System.Text.RegularExpressions.Regex.Replace(html, "<(script|style)[^>]*>.*?</\\1>", "", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        noTags = System.Text.RegularExpressions.Regex.Replace(noTags, "<br\\s*/?>|</p>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        noTags = System.Text.RegularExpressions.Regex.Replace(noTags, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(noTags);
    }

    public static async Task SendAsync(MailAccount a, string password, string to, string cc, string subject, string body, bool important, CancellationToken ct = default)
    {
        var msg = new MimeMessage();
        msg.From.Add(new MailboxAddress(a.Name, a.Email));
        foreach (var addr in Split(to)) msg.To.Add(MailboxAddress.Parse(addr));
        foreach (var addr in Split(cc)) msg.Cc.Add(MailboxAddress.Parse(addr));
        msg.Subject = subject;
        if (important) msg.Importance = MessageImportance.High;
        msg.Body = new TextPart("plain") { Text = body };

        using var smtp = new SmtpClient { Timeout = 30000 };
        await smtp.ConnectAsync(a.SmtpHost, a.SmtpPort, Map(a.SmtpSecurity), ct);
        if (smtp.Capabilities.HasFlag(SmtpCapabilities.Authentication))
            await smtp.AuthenticateAsync(Login(a), password, ct);
        await smtp.SendAsync(msg, ct);
        await smtp.DisconnectAsync(true, ct);
    }

    private static IEnumerable<string> Split(string s) =>
        (s ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
