using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>
/// L'IA lit le mail et ses documents joints (PDF, Word, texte), dit de quoi il s'agit, résume,
/// propose les tâches et rédige une réponse. Rien n'est envoyé : la réponse attend votre validation.
/// Moteur par défaut : IA GRATUITE qui tourne sur l'ordinateur (Ollama) — rien ne sort de chez vous.
/// En option : Claude (Anthropic), payant, avec votre propre clé d'API.
/// </summary>
public static class AiService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(6) };
    public const string KeyName = "ia-claude";
    public const string OllamaUrl = "http://127.0.0.1:11434";

    /// <summary>« local » (gratuit, sur l'ordinateur) ou « claude » (payant, en ligne).</summary>
    public static string Engine { get; set; } = "local";
    public static string LocalModel { get; set; } = "qwen2.5:7b";

    /// <summary>Modèles gratuits proposés (nom Ollama, description).</summary>
    public static readonly (string Name, string Label)[] LocalModels =
    {
        ("qwen2.5:7b", "Qwen 2.5 7B — rapide, bon en français (4,7 Go) — recommandé"),
        ("mistral-nemo", "Mistral NeMo 12B — meilleur en français, plus lent (7 Go)"),
        ("gemma3:12b", "Gemma 3 12B — très bon rédacteur, plus lent (8 Go)"),
        ("llama3.2:3b", "Llama 3.2 3B — très rapide, pour un petit ordinateur (2 Go)"),
    };

    public record Result(string Kind, string Summary, bool NeedsReply, string Draft, List<string> Tasks);

    public static bool HasKey => !string.IsNullOrWhiteSpace(SecretStore.Load(KeyName));
    /// <summary>L'IA choisie peut être utilisée (pour l'IA gratuite, la vérification se fait à l'appel).</summary>
    public static bool IsReady => Engine == "local" || HasKey;

    // ---------- IA gratuite sur l'ordinateur (Ollama) ----------

    /// <summary>Ollama est-il démarré, et quels modèles sont installés ?</summary>
    public static async Task<(bool Running, List<string> Models)> LocalStatusAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var text = await Http.GetStringAsync(OllamaUrl + "/api/tags", cts.Token);
            var models = new List<string>();
            if (JsonNode.Parse(text)?["models"] is JsonArray arr)
                foreach (var mo in arr) if (mo?["name"]?.ToString() is string n) models.Add(n);
            return (true, models);
        }
        catch
        {
            return (false, new List<string>());
        }
    }

    public static bool HasModel(IEnumerable<string> installed, string model) =>
        installed.Any(i => i.Equals(model, StringComparison.OrdinalIgnoreCase) || i.Equals(model + ":latest", StringComparison.OrdinalIgnoreCase));

    /// <summary>Télécharge un modèle gratuit dans Ollama, avec la progression (0 à 1).</summary>
    public static async Task PullAsync(string model, IProgress<(double Ratio, string Text)> progress, CancellationToken ct = default)
    {
        var body = new JsonObject { ["model"] = model, ["stream"] = true };
        using var req = new HttpRequestMessage(HttpMethod.Post, OllamaUrl + "/api/pull") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (line.Trim().Length == 0) continue;
            var n = JsonNode.Parse(line);
            if (n?["error"] != null) throw new InvalidOperationException(n["error"]!.ToString());
            var status = n?["status"]?.ToString() ?? "";
            double ratio = 0;
            if (n?["total"] is JsonNode t && n["completed"] is JsonNode c && t.GetValue<long>() > 0) ratio = (double)c.GetValue<long>() / t.GetValue<long>();
            progress.Report((ratio, status == "success" ? "Modèle installé" : status));
        }
    }

    private static async Task<string> AskLocalAsync(string prompt, CancellationToken ct)
    {
        var req = new JsonObject
        {
            ["model"] = LocalModel,
            ["stream"] = false,
            ["format"] = "json",
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = prompt } },
            ["options"] = new JsonObject { ["temperature"] = 0.3, ["num_ctx"] = 16384 },
        };
        try
        {
            using var msg = new HttpRequestMessage(HttpMethod.Post, OllamaUrl + "/api/chat") { Content = new StringContent(req.ToJsonString(), Encoding.UTF8, "application/json") };
            using var resp = await Http.SendAsync(msg, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                var err = JsonNode.Parse(text)?["error"]?.ToString() ?? text;
                if (err.Contains("not found", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("le modèle « " + LocalModel + " » n'est pas encore téléchargé : Réglages › Intelligence artificielle › Télécharger");
                throw new InvalidOperationException(err);
            }
            return JsonNode.Parse(text)?["message"]?["content"]?.ToString() ?? "";
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("l'IA gratuite n'est pas démarrée. Installez ou lancez Ollama : Réglages › Intelligence artificielle");
        }
    }

    public static async Task<Result> AnalyzeAsync(Mail m, string model, string signature, string myName, CancellationToken ct = default)
    {
        var local = Engine == "local";
        var key = SecretStore.Load(KeyName);
        if (!local && string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("ajoutez votre clé Claude dans Réglages › Intelligence artificielle, ou choisissez l'IA gratuite");
        var docLimit = local ? 9000 : 25000;

        var docs = new StringBuilder();
        foreach (var att in m.Attachments.Take(5))
        {
            var docText = ExtractText(att.Path);
            if (string.IsNullOrWhiteSpace(docText)) continue;
            if (docText.Length > docLimit) docText = docText[..docLimit] + "\n[… document tronqué …]";
            docs.Append("\n\n=== Document joint : ").Append(att.Name).Append(" ===\n").Append(docText);
        }

        var bodyLimit = local ? 8000 : 20000;
        var body = m.Body.Length > bodyLimit ? m.Body[..bodyLimit] : m.Body;
        var prompt =
            "Tu es l'assistant de messagerie de " + myName + ". Analyse le mail ci-dessous (et ses documents joints s'il y en a).\n" +
            "Réponds UNIQUEMENT avec un objet JSON, sans texte autour, de la forme :\n" +
            "{\"type\": \"…\", \"resume\": \"…\", \"faut_repondre\": true, \"reponse\": \"…\", \"taches\": [\"…\"]}\n" +
            "- type : 2 à 4 mots en français (ex. « Demande de contrat », « Avis sur document », « Demande de devis », « Facture », « Information », « Publicité »).\n" +
            "- resume : 1 à 3 phrases en français, avec les dates, montants et demandes précises.\n" +
            "- faut_repondre : false pour une publicité, une notification automatique ou un simple accusé.\n" +
            "- reponse : si une réponse est utile, rédige-la en français, dans la langue de l'expéditeur s'il n'écrit pas en français, " +
            "ton professionnel et cordial, prête à être relue. Pour un avis sur un document, donne un avis précis et argumenté point par point " +
            "à partir du contenu réel du document. N'invente ni prix, ni date, ni engagement : écris [à compléter] à la place. " +
            "Termine par cette signature exacte :\n" + signature + "\n" +
            "  Si aucune réponse n'est utile, mets une chaîne vide.\n" +
            "- taches : actions concrètes à faire pour " + myName + " (0 à 4, courtes).\n\n" +
            "=== Mail ===\nDe : " + m.From + " <" + m.FromEmail + ">\nObjet : " + m.Subject + "\nDate : " + m.Date.ToString("dd/MM/yyyy HH:mm") + "\n\n" + body + docs;

        string answer;
        if (local)
        {
            answer = await AskLocalAsync(prompt, ct);
        }
        else
        {
            answer = await AskClaudeAsync(prompt, model, key!, ct);
        }
        return ParseResult(answer);
    }

    private static async Task<string> AskClaudeAsync(string prompt, string model, string key, CancellationToken ct)
    {
        var req = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(model) ? "claude-sonnet-5-5" : model,
            ["max_tokens"] = 2000,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = prompt } },
        };
        using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = new StringContent(req.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        msg.Headers.Add("x-api-key", key);
        msg.Headers.Add("anthropic-version", "2023-06-01");
        using var resp = await Http.SendAsync(msg, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            var detail = text;
            try { detail = JsonNode.Parse(text)?["error"]?["message"]?.GetValue<string>() ?? text; } catch { }
            throw new InvalidOperationException("l'IA a refusé la demande : " + (detail.Length > 250 ? detail[..250] : detail));
        }
        return string.Concat((JsonNode.Parse(text)?["content"]?.AsArray() ?? new JsonArray())
            .Select(c => c?["text"]?.GetValue<string>() ?? ""));
    }

    private static Result ParseResult(string answer)
    {
        var start = answer.IndexOf('{');
        var end = answer.LastIndexOf('}');
        if (start < 0 || end <= start) throw new InvalidOperationException("réponse de l'IA illisible");
        var json = JsonNode.Parse(answer[start..(end + 1)])!;
        var tasks = new List<string>();
        if (json["taches"] is JsonArray arr)
            foreach (var t in arr) if (t != null && t.GetValueKind() == JsonValueKind.String && !string.IsNullOrWhiteSpace(t.GetValue<string>())) tasks.Add(t.GetValue<string>());
        bool needs = true;
        try { needs = json["faut_repondre"]?.GetValue<bool>() ?? true; } catch { }
        return new Result(
            json["type"]?.ToString() ?? "Message",
            json["resume"]?.ToString() ?? "",
            needs,
            json["reponse"]?.ToString() ?? "",
            tasks);
    }

    /// <summary>Texte d'un document joint : PDF, Word (.docx), texte. Les autres formats sont ignorés.</summary>
    public static string ExtractText(string path)
    {
        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            switch (ext)
            {
                case ".pdf":
                {
                    using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
                    var sb = new StringBuilder();
                    foreach (var page in pdf.GetPages())
                    {
                        sb.AppendLine(page.Text);
                        if (sb.Length > 40000) break;
                    }
                    return sb.ToString();
                }
                case ".docx":
                {
                    using var zip = ZipFile.OpenRead(path);
                    var entry = zip.GetEntry("word/document.xml");
                    if (entry == null) return "";
                    using var s = entry.Open();
                    var doc = XDocument.Load(s);
                    XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    return string.Join("\n", doc.Descendants(w + "p").Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value))));
                }
                case ".txt":
                case ".csv":
                case ".md":
                case ".eml":
                    return File.ReadAllText(path);
                default:
                    return "";
            }
        }
        catch
        {
            return "";
        }
    }
}
