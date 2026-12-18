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
/// Moteur : Claude (Anthropic), avec votre propre clé d'API.
/// </summary>
public static class AiService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };
    public const string KeyName = "ia-claude";

    public record Result(string Kind, string Summary, bool NeedsReply, string Draft, List<string> Tasks);

    public static bool HasKey => !string.IsNullOrWhiteSpace(SecretStore.Load(KeyName));

    public static async Task<Result> AnalyzeAsync(Mail m, string model, string signature, string myName, CancellationToken ct = default)
    {
        var key = SecretStore.Load(KeyName);
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("ajoutez votre clé d'IA dans Réglages › Intelligence artificielle");

        var docs = new StringBuilder();
        foreach (var att in m.Attachments.Take(5))
        {
            var docText = ExtractText(att.Path);
            if (string.IsNullOrWhiteSpace(docText)) continue;
            if (docText.Length > 25000) docText = docText[..25000] + "\n[… document tronqué …]";
            docs.Append("\n\n=== Document joint : ").Append(att.Name).Append(" ===\n").Append(docText);
        }

        var body = m.Body.Length > 20000 ? m.Body[..20000] : m.Body;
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
        var answer = string.Concat((JsonNode.Parse(text)?["content"]?.AsArray() ?? new JsonArray())
            .Select(c => c?["text"]?.GetValue<string>() ?? ""));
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
