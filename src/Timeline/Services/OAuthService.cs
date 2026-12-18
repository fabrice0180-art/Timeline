using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>
/// Connexion Microsoft 365 / Outlook.com et Google par la page officielle du fournisseur (OAuth 2, PKCE).
/// Timeline ne voit jamais le mot de passe : il reçoit un jeton, rangé dans le coffre-fort du système.
/// </summary>
public static class OAuthService
{
    public static string MicrosoftClientId { get; set; } = "";
    public static string GoogleClientId { get; set; } = "";
    public static string GoogleClientSecret { get; set; } = "";

    public const string Mail = "mail";
    public const string Graph = "graph";

    private const string MsAuth = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize";
    private const string MsToken = "https://login.microsoftonline.com/common/oauth2/v2.0/token";
    private const string GAuth = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string GToken = "https://oauth2.googleapis.com/token";

    private const string MsMailScopes = "https://outlook.office.com/IMAP.AccessAsUser.All https://outlook.office.com/SMTP.Send offline_access openid email profile";
    private const string MsGraphScopes = "https://graph.microsoft.com/Calendars.ReadWrite https://graph.microsoft.com/Contacts.Read https://graph.microsoft.com/User.Read offline_access";
    private const string GoogleScopes = "https://mail.google.com/ https://www.googleapis.com/auth/calendar https://www.googleapis.com/auth/contacts.readonly openid email profile";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly Dictionary<string, (string Token, DateTime Until)> Cache = new();

    public record SignInResult(string Email, string Name, string RefreshToken);

    public static bool IsConfigured(string provider) => provider == "microsoft"
        ? !string.IsNullOrWhiteSpace(MicrosoftClientId)
        : !string.IsNullOrWhiteSpace(GoogleClientId) && !string.IsNullOrWhiteSpace(GoogleClientSecret);

    private static string B64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Ouvre la page de connexion du fournisseur dans le navigateur du système et attend le retour.</summary>
    public static async Task<SignInResult> SignInAsync(string provider, Func<Uri, Task> openBrowser, CancellationToken ct)
    {
        var ms = provider == "microsoft";
        if (!IsConfigured(provider))
            throw new InvalidOperationException("Identifiant d'application manquant : Réglages › Connexions.");

        var verifier = B64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = B64Url(RandomNumberGenerator.GetBytes(16));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirect = (ms ? "http://localhost:" : "http://127.0.0.1:") + port + "/";
            var query = new Dictionary<string, string>
            {
                ["client_id"] = ms ? MicrosoftClientId : GoogleClientId,
                ["response_type"] = "code",
                ["redirect_uri"] = redirect,
                ["scope"] = ms ? MsMailScopes + " " + MsGraphScopes : GoogleScopes,
                ["code_challenge"] = challenge,
                ["code_challenge_method"] = "S256",
                ["state"] = state,
                ["prompt"] = ms ? "select_account" : "consent",
            };
            if (!ms) query["access_type"] = "offline";
            var url = (ms ? MsAuth : GAuth) + "?" + Form(query);
            await openBrowser(new Uri(url));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            // Le navigateur peut ouvrir des connexions vides ou demander l'icône : on attend la vraie réponse.
            TcpClient client;
            NetworkStream stream;
            Dictionary<string, string> args;
            while (true)
            {
                client = await listener.AcceptTcpClientAsync(timeout.Token);
                stream = client.GetStream();
                var buffer = new byte[8192];
                var read = await stream.ReadAsync(buffer, timeout.Token);
                var request = Encoding.ASCII.GetString(buffer, 0, read);
                var firstLine = request.Split("\r\n")[0];
                var parts = firstLine.Split(' ');
                var path = parts.Length > 1 ? parts[1] : "";
                if (path.StartsWith("/?", StringComparison.Ordinal))
                {
                    args = ParseQuery(path[2..]);
                    break;
                }
                try
                {
                    var nf = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(nf, timeout.Token);
                }
                catch { }
                client.Dispose();
            }
            using var _client = client;

            var ok = args.TryGetValue("code", out var code) && args.TryGetValue("state", out var st) && st == state;
            var html = "<!DOCTYPE html><html><head><meta charset='utf-8'><title>Timeline</title></head>" +
                       "<body style='font-family:Segoe UI,Helvetica,Arial;background:#F5F7FA;color:#13202F;text-align:center;padding-top:80px'>" +
                       (ok ? "<h2 style='color:#0E7C86'>Connexion réussie</h2><p>Vous pouvez fermer cet onglet et revenir dans Timeline.</p>"
                           : "<h2 style='color:#C62828'>Connexion annulée</h2><p>Revenez dans Timeline pour réessayer.</p>") +
                       "</body></html>";
            var body = Encoding.UTF8.GetBytes(html);
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(head, timeout.Token);
            await stream.WriteAsync(body, timeout.Token);

            if (!ok)
            {
                var err = args.TryGetValue("error_description", out var d) ? d : args.TryGetValue("error", out var e) ? e : "réponse inattendue";
                throw new InvalidOperationException("Connexion refusée : " + err);
            }

            var form = new Dictionary<string, string>
            {
                ["client_id"] = ms ? MicrosoftClientId : GoogleClientId,
                ["grant_type"] = "authorization_code",
                ["code"] = code!,
                ["redirect_uri"] = redirect,
                ["code_verifier"] = verifier,
            };
            if (ms) form["scope"] = MsMailScopes;
            else form["client_secret"] = GoogleClientSecret;
            using var doc = await PostAsync(ms ? MsToken : GToken, form, ct);
            var root = doc.RootElement;
            var access = root.GetProperty("access_token").GetString()!;
            var refresh = root.TryGetProperty("refresh_token", out var r) ? r.GetString() ?? "" : "";
            var expires = root.TryGetProperty("expires_in", out var x) ? x.GetInt32() : 3000;
            var (email, name) = root.TryGetProperty("id_token", out var idt) ? ReadIdToken(idt.GetString() ?? "") : ("", "");
            if (string.IsNullOrEmpty(refresh)) throw new InvalidOperationException("Le fournisseur n'a pas donné d'autorisation durable. Réessayez.");
            Cache["new:" + email + ":" + Mail] = (access, DateTime.UtcNow.AddSeconds(expires - 120));
            return new SignInResult(email, string.IsNullOrWhiteSpace(name) ? email : name, refresh);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Jeton d'accès valide pour un compte (renouvelé automatiquement).</summary>
    public static async Task<string> GetAccessTokenAsync(MailAccount a, string resource, CancellationToken ct = default)
    {
        var key = a.Id + ":" + resource;
        if (Cache.TryGetValue(key, out var c) && c.Until > DateTime.UtcNow) return c.Token;
        var refresh = SecretStore.Load(a.Id) ?? throw new InvalidOperationException("reconnectez le compte (Fichier › Comptes)");
        var ms = a.Provider == "microsoft";
        var form = new Dictionary<string, string>
        {
            ["client_id"] = ms ? MicrosoftClientId : GoogleClientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refresh,
        };
        if (ms) form["scope"] = resource == Graph ? MsGraphScopes : MsMailScopes;
        else form["client_secret"] = GoogleClientSecret;
        using var doc = await PostAsync(ms ? MsToken : GToken, form, ct);
        var root = doc.RootElement;
        var access = root.GetProperty("access_token").GetString()!;
        var expires = root.TryGetProperty("expires_in", out var x) ? x.GetInt32() : 3000;
        if (root.TryGetProperty("refresh_token", out var nr) && !string.IsNullOrEmpty(nr.GetString()) && nr.GetString() != refresh)
            SecretStore.Save(a.Id, nr.GetString()!);
        Cache[key] = (access, DateTime.UtcNow.AddSeconds(expires - 120));
        return access;
    }

    private static async Task<JsonDocument> PostAsync(string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var resp = await Http.PostAsync(url, new FormUrlEncodedContent(form), ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            string detail = text;
            try
            {
                using var e = JsonDocument.Parse(text);
                if (e.RootElement.TryGetProperty("error_description", out var d)) detail = d.GetString() ?? text;
                else if (e.RootElement.TryGetProperty("error", out var er)) detail = er.ToString();
            }
            catch { }
            throw new InvalidOperationException("Autorisation refusée par le fournisseur : " + (detail.Length > 300 ? detail[..300] : detail));
        }
        return JsonDocument.Parse(text);
    }

    private static (string Email, string Name) ReadIdToken(string jwt)
    {
        try
        {
            var part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
            part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(part));
            var r = doc.RootElement;
            var email = r.TryGetProperty("email", out var e) ? e.GetString() ?? "" : "";
            if (email.Length == 0 && r.TryGetProperty("preferred_username", out var p)) email = p.GetString() ?? "";
            var name = r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            return (email, name);
        }
        catch
        {
            return ("", "");
        }
    }

    private static string Form(Dictionary<string, string> q)
    {
        var sb = new StringBuilder();
        foreach (var kv in q)
        {
            if (sb.Length > 0) sb.Append('&');
            sb.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
        }
        return sb.ToString();
    }

    private static Dictionary<string, string> ParseQuery(string q)
    {
        var d = new Dictionary<string, string>();
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = pair.IndexOf('=');
            var k = Uri.UnescapeDataString((i < 0 ? pair : pair[..i]).Replace('+', ' '));
            var v = i < 0 ? "" : Uri.UnescapeDataString(pair[(i + 1)..].Replace('+', ' '));
            d[k] = v;
        }
        return d;
    }
}
