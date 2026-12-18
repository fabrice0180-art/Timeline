using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Timeline.Services;

/// <summary>
/// Mise en forme simple du message : **gras**, *italique*, __souligné__, ==surligné==, [rouge]texte[/rouge],
/// lignes « • » ou « 1. » pour les listes, « # » pour un titre.
/// Converti en HTML à l'envoi (le destinataire voit la mise en forme) et en aperçu dans Timeline.
/// </summary>
public static partial class Markup
{
    private static readonly (string Tag, string Css)[] Colors =
    {
        ("rouge", "#C62828"), ("vert", "#0E7C86"), ("bleu", "#0F6CBD"), ("orange", "#C2410C"),
    };

    [GeneratedRegex(@"\*\*(.+?)\*\*")] private static partial Regex Bold();
    [GeneratedRegex(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)")] private static partial Regex Italic();
    [GeneratedRegex(@"__(.+?)__")] private static partial Regex Under();
    [GeneratedRegex(@"==(.+?)==")] private static partial Regex Mark();
    [GeneratedRegex(@"\[(rouge|vert|bleu|orange)\](.+?)\[/\1\]")] private static partial Regex Color();
    [GeneratedRegex(@"(https?://[^\s<]+)")] private static partial Regex Link();

    public static bool HasFormatting(string s) =>
        s.Contains("**") || s.Contains("__") || s.Contains("==") || s.Contains("[rouge]") || s.Contains("[vert]") ||
        s.Contains("[bleu]") || s.Contains("[orange]") || Regex.IsMatch(s, @"(^|\n)(# |• |\d+\. )") || Italic().IsMatch(s);

    public static string ToPlain(string s)
    {
        s = Bold().Replace(s, "$1");
        s = Under().Replace(s, "$1");
        s = Mark().Replace(s, "$1");
        s = Color().Replace(s, "$2");
        s = Italic().Replace(s, "$1");
        return Regex.Replace(s, @"(^|\n)# ", "$1");
    }

    public static string ToHtml(string s)
    {
        var sb = new StringBuilder("<div style=\"font-family:Segoe UI,Helvetica,Arial,sans-serif;font-size:14px;color:#13202F;line-height:1.5\">");
        var inUl = false;
        var inOl = false;
        foreach (var raw in s.Replace("\r", "").Split('\n'))
        {
            var line = raw;
            var bullet = line.StartsWith("• ") || line.StartsWith("- ");
            var number = Regex.IsMatch(line, @"^\d+\. ");
            if (!bullet && inUl) { sb.Append("</ul>"); inUl = false; }
            if (!number && inOl) { sb.Append("</ol>"); inOl = false; }
            if (bullet)
            {
                if (!inUl) { sb.Append("<ul style=\"margin:4px 0\">"); inUl = true; }
                sb.Append("<li>").Append(Inline(line[2..])).Append("</li>");
            }
            else if (number)
            {
                if (!inOl) { sb.Append("<ol style=\"margin:4px 0\">"); inOl = true; }
                sb.Append("<li>").Append(Inline(line[(line.IndexOf(". ") + 2)..])).Append("</li>");
            }
            else if (line.StartsWith("# "))
                sb.Append("<div style=\"font-size:18px;font-weight:bold;margin:8px 0 4px\">").Append(Inline(line[2..])).Append("</div>");
            else
                sb.Append(line.Length == 0 ? "<br>" : "<div>" + Inline(line) + "</div>");
        }
        if (inUl) sb.Append("</ul>");
        if (inOl) sb.Append("</ol>");
        return sb.Append("</div>").ToString();
    }

    private static string Inline(string text)
    {
        var s = WebUtility.HtmlEncode(text);
        s = Link().Replace(s, "<a href=\"$1\">$1</a>");
        s = Bold().Replace(s, "<b>$1</b>");
        s = Under().Replace(s, "<u>$1</u>");
        s = Mark().Replace(s, "<span style=\"background:#FFF1A8\">$1</span>");
        s = Color().Replace(s, m => "<span style=\"color:" + Css(m.Groups[1].Value) + "\">" + m.Groups[2].Value + "</span>");
        s = Italic().Replace(s, "<i>$1</i>");
        return s;
    }

    private static string Css(string tag)
    {
        foreach (var (t, c) in Colors) if (t == tag) return c;
        return "#13202F";
    }

    /// <summary>Aperçu dans Timeline : texte mis en forme (gras, italique, souligné, couleurs, titres, listes).</summary>
    public static List<Inline> ToInlines(string s)
    {
        var list = new List<Inline>();
        var lines = s.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var title = line.StartsWith("# ");
            if (title) line = line[2..];
            foreach (var run in Runs(line))
            {
                if (title) { run.FontWeight = FontWeight.Bold; run.FontSize = 18; }
                list.Add(run);
            }
            if (i < lines.Length - 1) list.Add(new LineBreak());
        }
        return list;
    }

    private static IEnumerable<Run> Runs(string line)
    {
        // Découpe la ligne en morceaux de même style
        var pattern = new Regex(@"\*\*(.+?)\*\*|__(.+?)__|==(.+?)==|\[(rouge|vert|bleu|orange)\](.+?)\[/\4\]|(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)");
        var pos = 0;
        foreach (Match m in pattern.Matches(line))
        {
            if (m.Index > pos) yield return new Run(line[pos..m.Index]);
            if (m.Groups[1].Success) yield return new Run(m.Groups[1].Value) { FontWeight = FontWeight.Bold };
            else if (m.Groups[2].Success) yield return new Run(m.Groups[2].Value) { TextDecorations = TextDecorations.Underline };
            else if (m.Groups[3].Success) yield return new Run(m.Groups[3].Value) { Background = new SolidColorBrush(Avalonia.Media.Color.Parse("#FFF1A8")) };
            else if (m.Groups[5].Success) yield return new Run(m.Groups[5].Value) { Foreground = new SolidColorBrush(Avalonia.Media.Color.Parse(Css(m.Groups[4].Value))) };
            else if (m.Groups[6].Success) yield return new Run(m.Groups[6].Value) { FontStyle = FontStyle.Italic };
            pos = m.Index + m.Length;
        }
        if (pos < line.Length) yield return new Run(line[pos..]);
    }
}
