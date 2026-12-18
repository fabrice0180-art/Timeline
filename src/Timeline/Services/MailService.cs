using System;
using System.Collections.Generic;
using System.IO;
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
    public const string Inbox = "Boîte de réception";
    public const string Sent = "Éléments envoyés";
    public const string Junk = "Courrier indésirable";

    public static SecureSocketOptions Map(MailSecurity s) => s switch
    {
        MailSecurity.Ssl => SecureSocketOptions.SslOnConnect,
        MailSecurity.StartTls => SecureSocketOptions.StartTls,
        _ => SecureSocketOptions.None,
    };

    private static string Login(MailAccount a) => string.IsNullOrWhiteSpace(a.UserName) ? a.Email : a.UserName;

    /// <summary>Identification : mot de passe (coffre-fort du système) ou jeton Microsoft / Google.</summary>
    private static async Task AuthAsync(IMailService client, MailAccount a, string? password, CancellationToken ct)
    {
        if (a.IsOAuth)
        {
            var token = await OAuthService.GetAccessTokenAsync(a, OAuthService.Mail, ct);
            await client.AuthenticateAsync(new SaslMechanismOAuth2(a.Email, token), ct);
        }
        else
        {
            var pwd = password ?? SecretStore.Load(a.Id) ?? throw new InvalidOperationException("mot de passe à ressaisir (Fichier › Comptes)");
            await client.AuthenticateAsync(Login(a), pwd, ct);
        }
    }

    private static async Task<ImapClient> ImapAsync(MailAccount a, string? password, CancellationToken ct)
    {
        var imap = new ImapClient { Timeout = 30000 };
        await imap.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
        await AuthAsync(imap, a, password, ct);
        return imap;
    }

    // ---------- Test de connexion ----------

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
                await AuthAsync(imap, a, password, ct);
                lines.Add("✔ Identification acceptée");
                await imap.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
                lines.Add("✔ Boîte de réception : " + imap.Inbox.Count + " message(s)");
                await imap.DisconnectAsync(true, ct);
            }
            else
            {
                using var pop = new Pop3Client { Timeout = 15000 };
                await pop.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
                lines.Add("✔ Serveur POP joint" + (pop.IsSecure ? " (connexion chiffrée, certificat vérifié)" : " — ATTENTION : connexion NON chiffrée"));
                await AuthAsync(pop, a, password, ct);
                lines.Add("✔ Identification acceptée");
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
                await AuthAsync(smtp, a, password, ct);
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
        AuthenticationException => "identification refusée (Gmail, Yahoo, iCloud : mot de passe d'application obligatoire ; Microsoft : utilisez « Se connecter avec Microsoft »).",
        SslHandshakeException => "le certificat du serveur n'est pas valide : connexion refusée pour vous protéger.",
        System.Net.Sockets.SocketException => "serveur introuvable ou port fermé. Vérifiez le nom du serveur, le port et votre connexion Internet.",
        OperationCanceledException or TimeoutException => "le serveur ne répond pas (délai dépassé).",
        _ => ex.Message,
    };

    // ---------- Correspondance des dossiers serveur ↔ Timeline ----------

    /// <summary>Nom du dossier dans Timeline pour un dossier du serveur.</summary>
    public static string LocalFolder(IMailFolder f)
    {
        if (f.Attributes.HasFlag(FolderAttributes.Inbox) || f.FullName.Equals("INBOX", StringComparison.OrdinalIgnoreCase)) return Inbox;
        if (f.Attributes.HasFlag(FolderAttributes.Sent)) return Sent;
        if (f.Attributes.HasFlag(FolderAttributes.Junk)) return Junk;
        return "Archives/" + f.FullName.Replace(f.DirectorySeparator, '/');
    }

    private static bool Skip(IMailFolder f) =>
        !f.Exists
        || f.Attributes.HasFlag(FolderAttributes.NoSelect)
        || f.Attributes.HasFlag(FolderAttributes.NonExistent)
        || f.Attributes.HasFlag(FolderAttributes.Trash)
        || f.Attributes.HasFlag(FolderAttributes.Drafts)
        || f.Attributes.HasFlag(FolderAttributes.All)
        || f.Attributes.HasFlag(FolderAttributes.Flagged)
        || f.Attributes.HasFlag(FolderAttributes.Important);

    public record SyncResult(List<Mail> Added, HashSet<string> Removed, Dictionary<string, (bool Unread, bool Flagged)> Flags, List<string> Folders);

    /// <summary>
    /// Synchronise un compte : tous les dossiers (IMAP) ou la boîte de réception (POP).
    /// Ne télécharge que les messages pas encore connus ; renvoie l'état lu / suivi des messages déjà connus
    /// et ceux qui ont disparu du serveur.
    /// </summary>
    public static async Task<SyncResult> SyncAsync(MailAccount a, ISet<string> known, CancellationToken ct = default)
    {
        var added = new List<Mail>();
        var removed = new HashSet<string>();
        var flags = new Dictionary<string, (bool, bool)>();
        var folders = new List<string>();
        IBrush brush = a.Brush;

        if (a.IncomingKind == IncomingKind.Pop3 && !a.IsOAuth)
        {
            using var pop = new Pop3Client { Timeout = 30000 };
            await pop.ConnectAsync(a.IncomingHost, a.IncomingPort, Map(a.IncomingSecurity), ct);
            await AuthAsync(pop, a, null, ct);
            var count = pop.Count;
            IList<string>? uids = null;
            try { if (pop.Capabilities.HasFlag(Pop3Capabilities.UIDL)) uids = await pop.GetMessageUidsAsync(ct); } catch { }
            for (var i = count - 1; i >= Math.Max(0, count - 50); i--)
            {
                var id = a.Id + ":pop:" + (uids != null ? uids[i] : i.ToString());
                if (known.Contains(id)) continue;
                var msg = await pop.GetMessageAsync(i, ct);
                var m = ToMail(msg, a, brush, true, id);
                m.Folder = Inbox;
                added.Add(m);
            }
            await pop.DisconnectAsync(true, ct);
            return new SyncResult(added, removed, flags, folders);
        }

        using var imap = await ImapAsync(a, null, ct);
        var all = new List<IMailFolder> { imap.Inbox };
        try
        {
            if (imap.PersonalNamespaces.Count > 0)
                foreach (var f in await imap.GetFoldersAsync(imap.PersonalNamespaces[0], false, ct))
                    if (!Skip(f) && f.FullName != imap.Inbox.FullName) all.Add(f);
        }
        catch { }

        foreach (var folder in all.Take(40))
        {
            ct.ThrowIfCancellationRequested();
            var local = LocalFolder(folder);
            folders.Add(local);
            try
            {
                await folder.OpenAsync(FolderAccess.ReadOnly, ct);
                var prefix = a.Id + ":" + folder.FullName + ":" + folder.UidValidity + ":";
                if (folder.Count == 0)
                {
                    foreach (var k in known) if (k.StartsWith(prefix, StringComparison.Ordinal)) removed.Add(k);
                    await folder.CloseAsync(false, ct);
                    continue;
                }
                var max = folder == imap.Inbox ? 60 : 25;
                var start = Math.Max(0, folder.Count - max);
                var items = await folder.FetchAsync(start, -1, new FetchRequest(MessageSummaryItems.Flags | MessageSummaryItems.UniqueId), ct);
                var seenIds = new HashSet<string>();
                uint minUid = uint.MaxValue;
                foreach (var s in items.Reverse())
                {
                    var id = prefix + s.UniqueId.Id;
                    seenIds.Add(id);
                    minUid = Math.Min(minUid, s.UniqueId.Id);
                    var unread = !(s.Flags?.HasFlag(MessageFlags.Seen) ?? false);
                    var flagged = s.Flags?.HasFlag(MessageFlags.Flagged) ?? false;
                    if (known.Contains(id)) { flags[id] = (unread, flagged); continue; }
                    var msg = await folder.GetMessageAsync(s.UniqueId, ct);
                    var m = ToMail(msg, a, brush, unread, id);
                    m.Flagged = flagged;
                    m.Folder = local;
                    m.ServerFolder = folder.FullName;
                    m.ServerUid = s.UniqueId.Id;
                    added.Add(m);
                }
                // Messages supprimés ou déplacés ailleurs (dans la plage relue)
                foreach (var k in known)
                {
                    if (!k.StartsWith(prefix, StringComparison.Ordinal) || seenIds.Contains(k)) continue;
                    if (uint.TryParse(k[prefix.Length..], out var u) && u >= minUid) removed.Add(k);
                }
                await folder.CloseAsync(false, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Un dossier illisible n'empêche pas les autres
            }
        }
        await imap.DisconnectAsync(true, ct);
        return new SyncResult(added, removed, flags, folders);
    }

    private static Mail ToMail(MimeMessage m, MailAccount a, IBrush brush, bool unread, string id)
    {
        var from = m.From.Mailboxes.FirstOrDefault();
        var date = m.Date.LocalDateTime;
        var mail = new Mail
        {
            Id = id,
            MessageId = m.MessageId ?? "",
            From = string.IsNullOrWhiteSpace(from?.Name) ? from?.Address ?? "(inconnu)" : from!.Name,
            FromEmail = from?.Address ?? "",
            To = string.Join(", ", m.To.Mailboxes.Select(x => x.Address)),
            Organization = from?.Domain ?? "",
            Account = a.Name,
            AccountId = a.Id,
            AccountBrush = brush,
            Subject = string.IsNullOrWhiteSpace(m.Subject) ? "(sans objet)" : m.Subject,
            Body = (m.TextBody ?? StripHtml(m.HtmlBody ?? "")).Trim(),
            Date = date,
            Time = date.Date == DateTime.Today ? date.ToString("HH:mm") : date.ToString("dd/MM"),
            Unread = unread,
        };

        // Pièces jointes : enregistrées sur l'ordinateur pour les ouvrir et les faire lire par l'IA
        foreach (var part in m.Attachments.OfType<MimePart>().Take(15))
        {
            try
            {
                var name = string.IsNullOrWhiteSpace(part.FileName) ? "piece-jointe" : Path.GetFileName(part.FileName);
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                var path = Path.Combine(Storage.AttachmentFolder(id), name);
                if (!File.Exists(path))
                {
                    using var fs = File.Create(path);
                    part.Content.DecodeTo(fs);
                }
                mail.Attachments.Add(new AttachmentInfo { Name = name, Path = path, Size = new FileInfo(path).Length });
            }
            catch { }
        }
        if (mail.Attachments.Count > 0) mail.Attachment = mail.Attachments[0].Name;
        return mail;
    }

    private static string StripHtml(string html)
    {
        var noTags = System.Text.RegularExpressions.Regex.Replace(html, "<(script|style)[^>]*>.*?</\\1>", "", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        noTags = System.Text.RegularExpressions.Regex.Replace(noTags, "<br\\s*/?>|</p>|</div>|</tr>|</li>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        noTags = System.Text.RegularExpressions.Regex.Replace(noTags, "<[^>]+>", "");
        noTags = System.Net.WebUtility.HtmlDecode(noTags);
        return System.Text.RegularExpressions.Regex.Replace(noTags, "\n{3,}", "\n\n");
    }

    // ---------- Actions sur le serveur ----------

    private static async Task<IMailFolder> OpenAsync(ImapClient imap, string fullName, CancellationToken ct)
    {
        var f = await imap.GetFolderAsync(fullName, ct);
        await f.OpenAsync(FolderAccess.ReadWrite, ct);
        return f;
    }

    private static bool OnServer(MailAccount a, Mail m) =>
        a.IncomingKind == IncomingKind.Imap && m.ServerUid != 0 && !string.IsNullOrEmpty(m.ServerFolder);

    public static async Task MarkSeenAsync(MailAccount a, Mail m, bool seen, CancellationToken ct = default)
    {
        if (!OnServer(a, m)) return;
        using var imap = await ImapAsync(a, null, ct);
        var f = await OpenAsync(imap, m.ServerFolder, ct);
        var uid = new UniqueId(m.ServerUid);
        if (seen) await f.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
        else await f.RemoveFlagsAsync(uid, MessageFlags.Seen, true, ct);
        await imap.DisconnectAsync(true, ct);
    }

    public static async Task SetFlaggedAsync(MailAccount a, Mail m, bool flagged, CancellationToken ct = default)
    {
        if (!OnServer(a, m)) return;
        using var imap = await ImapAsync(a, null, ct);
        var f = await OpenAsync(imap, m.ServerFolder, ct);
        var uid = new UniqueId(m.ServerUid);
        if (flagged) await f.AddFlagsAsync(uid, MessageFlags.Flagged, true, ct);
        else await f.RemoveFlagsAsync(uid, MessageFlags.Flagged, true, ct);
        await imap.DisconnectAsync(true, ct);
    }

    /// <summary>Déplace le message sur le serveur et renvoie son nouvel identifiant. localFolder : « Boîte de réception », « Archives/Clients/Orion »…</summary>
    public static async Task<string?> MoveAsync(MailAccount a, Mail m, string localFolder, CancellationToken ct = default)
    {
        if (!OnServer(a, m)) return null;
        using var imap = await ImapAsync(a, null, ct);
        var source = await OpenAsync(imap, m.ServerFolder, ct);
        IMailFolder dest;
        if (localFolder == Inbox) dest = imap.Inbox;
        else if (localFolder == Junk && imap.Capabilities.HasFlag(ImapCapabilities.SpecialUse) && imap.GetFolder(SpecialFolder.Junk) is IMailFolder junk) dest = junk;
        else dest = await EnsureFolderAsync(imap, localFolder.StartsWith("Archives/", StringComparison.Ordinal) ? localFolder["Archives/".Length..] : localFolder, ct);
        var moved = await source.MoveToAsync(new UniqueId(m.ServerUid), dest, ct);
        await dest.StatusAsync(StatusItems.UidValidity, ct);
        m.ServerFolder = dest.FullName;
        m.ServerUid = moved.HasValue ? moved.Value.Id : 0;
        await imap.DisconnectAsync(true, ct);
        return m.ServerUid == 0 ? null : a.Id + ":" + dest.FullName + ":" + dest.UidValidity + ":" + m.ServerUid;
    }

    /// <summary>Met le message à la corbeille du serveur.</summary>
    public static async Task DeleteAsync(MailAccount a, Mail m, CancellationToken ct = default)
    {
        if (!OnServer(a, m)) return;
        using var imap = await ImapAsync(a, null, ct);
        var source = await OpenAsync(imap, m.ServerFolder, ct);
        IMailFolder? trash = null;
        if (imap.Capabilities.HasFlag(ImapCapabilities.SpecialUse)) trash = imap.GetFolder(SpecialFolder.Trash);
        if (trash != null && trash.FullName != source.FullName)
            await source.MoveToAsync(new UniqueId(m.ServerUid), trash, ct);
        else
        {
            await source.AddFlagsAsync(new UniqueId(m.ServerUid), MessageFlags.Deleted, true, ct);
            await source.ExpungeAsync(ct);
        }
        await imap.DisconnectAsync(true, ct);
    }

    private static async Task<IMailFolder> EnsureFolderAsync(ImapClient imap, string path, CancellationToken ct)
    {
        IMailFolder parent = imap.GetFolder(imap.PersonalNamespaces[0]);
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            IMailFolder? child = null;
            foreach (var sub in await parent.GetSubfoldersAsync(false, ct))
                if (sub.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) { child = sub; break; }
            parent = child ?? await parent.CreateAsync(part, true, ct);
        }
        return parent;
    }

    // ---------- Envoi ----------

    public static async Task SendAsync(MailAccount a, string to, string cc, string subject, string plain, string? html,
        IReadOnlyList<string> attachments, bool important, CancellationToken ct = default)
    {
        var msg = new MimeMessage();
        msg.From.Add(new MailboxAddress(a.Name, a.Email));
        foreach (var addr in Split(to)) msg.To.Add(MailboxAddress.Parse(addr));
        foreach (var addr in Split(cc)) msg.Cc.Add(MailboxAddress.Parse(addr));
        msg.Subject = subject;
        if (important) msg.Importance = MessageImportance.High;
        var builder = new BodyBuilder { TextBody = plain };
        if (html != null) builder.HtmlBody = html;
        foreach (var path in attachments) builder.Attachments.Add(path);
        msg.Body = builder.ToMessageBody();

        using (var smtp = new SmtpClient { Timeout = 60000 })
        {
            await smtp.ConnectAsync(a.SmtpHost, a.SmtpPort, Map(a.SmtpSecurity), ct);
            if (smtp.Capabilities.HasFlag(SmtpCapabilities.Authentication))
                await AuthAsync(smtp, a, null, ct);
            await smtp.SendAsync(msg, ct);
            await smtp.DisconnectAsync(true, ct);
        }

        // Gmail et Microsoft rangent eux-mêmes une copie ; pour les autres serveurs IMAP, on la range dans « Envoyés ».
        if (!a.IsOAuth && a.IncomingKind == IncomingKind.Imap && !a.IncomingHost.Contains("gmail", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var imap = await ImapAsync(a, null, ct);
                IMailFolder? sent = imap.Capabilities.HasFlag(ImapCapabilities.SpecialUse) ? imap.GetFolder(SpecialFolder.Sent) : null;
                if (sent != null) await sent.AppendAsync(new AppendRequest(msg, MessageFlags.Seen), ct);
                await imap.DisconnectAsync(true, ct);
            }
            catch { }
        }
    }

    private static IEnumerable<string> Split(string s) =>
        (s ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
