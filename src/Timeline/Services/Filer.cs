using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>
/// Classement après lecture : propose le dossier d'archivage d'après l'expéditeur, l'objet et le contenu.
/// Si la meilleure proposition est sûre (≥ 85 %), le mail est classé seul ; sinon l'utilisateur choisit.
/// </summary>
public static class Filer
{
    public const int SureThreshold = 85;

    public static string Norm(string s)
    {
        var d = (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    public static List<FilingChoice> Suggest(Mail m, IEnumerable<Folder> folders, IDictionary<string, string> remembered, IEnumerable<FilingRule>? rules = null)
    {
        var list = new List<FilingChoice>();
        var archive = folders.Where(f => f.Path.StartsWith("Archives/", StringComparison.Ordinal)).ToList();

        // Règles créées par l'utilisateur : prioritaires
        foreach (var r in rules ?? Enumerable.Empty<FilingRule>())
        {
            if (string.IsNullOrWhiteSpace(r.Contains) || string.IsNullOrWhiteSpace(r.Folder)) continue;
            var target = r.Field == "Objet" ? m.Subject : m.From + " " + m.FromEmail;
            if (!Norm(target).Contains(Norm(r.Contains.Trim()))) continue;
            var f = archive.FirstOrDefault(x => x.Path == r.Folder) ?? new Folder { Path = r.Folder };
            if (list.All(c => c.Folder.Path != f.Path)) list.Add(new FilingChoice { Folder = f, Percent = 100, Reason = "Règle : " + r.Label });
        }

        if (!string.IsNullOrEmpty(m.FromEmail) && remembered.TryGetValue(m.FromEmail.ToLowerInvariant(), out var path))
        {
            var f = archive.FirstOrDefault(x => x.Path == path);
            if (f != null && list.All(c => c.Folder.Path != f.Path)) list.Add(new FilingChoice { Folder = f, Percent = 99, Reason = "Vous avez déjà classé cet expéditeur ici" });
        }

        var from = Norm(m.From + " " + m.FromEmail + " " + m.Organization);
        var subject = Norm(m.Subject);
        var body = Norm(m.Body);

        foreach (var f in archive)
        {
            if (list.Any(c => c.Folder.Path == f.Path)) continue;
            int score = 0;
            string reason = "";
            var keys = f.Keywords.Length > 0 ? f.Keywords : new[] { Norm(f.Name) };
            foreach (var k in keys.Select(Norm))
            {
                if (k.Length < 3) continue;
                if (from.Contains(k) && score < 90) { score = 90; reason = "Expéditeur : " + m.From; }
                else if (subject.Contains(k) && score < 72) { score = 72; reason = "Objet : « " + k + " »"; }
                else if (body.Contains(k) && score < 55) { score = 55; reason = "Contenu : « " + k + " »"; }
            }
            if (score > 0) list.Add(new FilingChoice { Folder = f, Percent = score, Reason = reason });
        }
        return list.OrderByDescending(c => c.Percent).Take(3).ToList();
    }
}
