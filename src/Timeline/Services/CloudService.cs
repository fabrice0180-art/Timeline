using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>Agenda et contacts des comptes Microsoft 365 / Outlook.com (Microsoft Graph) et Google.</summary>
public static class CloudService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };

    private static async Task<JsonDocument> GetAsync(MailAccount a, string url, CancellationToken ct)
    {
        var token = await OAuthService.GetAccessTokenAsync(a, a.Provider == "microsoft" ? OAuthService.Graph : OAuthService.Mail, ct);
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (a.Provider == "microsoft") req.Headers.TryAddWithoutValidation("Prefer", "outlook.timezone=\"UTC\"");
        using var resp = await Http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(Short(text));
        return JsonDocument.Parse(text);
    }

    private static async Task<JsonDocument> PostAsync(MailAccount a, string url, JsonNode body, CancellationToken ct)
    {
        var token = await OAuthService.GetAccessTokenAsync(a, a.Provider == "microsoft" ? OAuthService.Graph : OAuthService.Mail, ct);
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await Http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(Short(text));
        return JsonDocument.Parse(text);
    }

    private static string Short(string s) => s.Length > 300 ? s[..300] : s;

    private static string Iso(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Str(JsonElement e, params string[] path)
    {
        foreach (var p in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out var next)) return "";
            e = next;
        }
        return e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.ValueKind == JsonValueKind.True ? "true" : "";
    }

    // ---------- Agenda ----------

    public static async Task<List<CalendarEvent>> EventsAsync(MailAccount a, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var list = new List<CalendarEvent>();
        if (a.Provider == "microsoft")
        {
            var url = "https://graph.microsoft.com/v1.0/me/calendarView?startDateTime=" + Iso(from) + "&endDateTime=" + Iso(to) +
                      "&$top=200&$orderby=start/dateTime&$select=subject,start,end,location,isOnlineMeeting,onlineMeeting,onlineMeetingProvider";
            using var doc = await GetAsync(a, url, ct);
            foreach (var e in doc.RootElement.GetProperty("value").EnumerateArray())
            {
                var start = DateTime.SpecifyKind(DateTime.Parse(Str(e, "start", "dateTime"), CultureInfo.InvariantCulture), DateTimeKind.Utc).ToLocalTime();
                var end = DateTime.SpecifyKind(DateTime.Parse(Str(e, "end", "dateTime"), CultureInfo.InvariantCulture), DateTimeKind.Utc).ToLocalTime();
                var join = Str(e, "onlineMeeting", "joinUrl");
                list.Add(new CalendarEvent
                {
                    Start = start, End = end, Time = start.ToString("HH:mm"), Title = Str(e, "subject"),
                    Place = Str(e, "location", "displayName"), JoinUrl = join,
                    Teams = Str(e, "onlineMeetingProvider") == "teamsForBusiness" || join.Contains("teams.microsoft", StringComparison.OrdinalIgnoreCase),
                    Source = a.Name,
                });
            }
        }
        else if (a.Provider == "google")
        {
            var url = "https://www.googleapis.com/calendar/v3/calendars/primary/events?singleEvents=true&orderBy=startTime&maxResults=250&timeMin=" +
                      Uri.EscapeDataString(Iso(from) + "Z") + "&timeMax=" + Uri.EscapeDataString(Iso(to) + "Z");
            using var doc = await GetAsync(a, url, ct);
            if (doc.RootElement.TryGetProperty("items", out var items))
                foreach (var e in items.EnumerateArray())
                {
                    var allDay = Str(e, "start", "dateTime").Length == 0;
                    var start = allDay ? DateTime.Parse(Str(e, "start", "date"), CultureInfo.InvariantCulture)
                                       : DateTimeOffset.Parse(Str(e, "start", "dateTime"), CultureInfo.InvariantCulture).LocalDateTime;
                    var end = allDay ? DateTime.Parse(Str(e, "end", "date"), CultureInfo.InvariantCulture)
                                     : DateTimeOffset.Parse(Str(e, "end", "dateTime"), CultureInfo.InvariantCulture).LocalDateTime;
                    var join = Str(e, "hangoutLink");
                    var desc = Str(e, "description") + " " + Str(e, "location");
                    var teams = desc.Contains("teams.microsoft.com", StringComparison.OrdinalIgnoreCase);
                    list.Add(new CalendarEvent
                    {
                        Start = start, End = end, Time = allDay ? "Journée" : start.ToString("HH:mm"), Title = Str(e, "summary"),
                        Place = Str(e, "location"), JoinUrl = join, Teams = teams, Source = a.Name,
                    });
                }
        }
        return list;
    }

    /// <summary>Crée un rendez-vous ; avec Microsoft 365, peut créer directement la réunion Teams.</summary>
    public static async Task<string> CreateEventAsync(MailAccount a, string title, DateTime start, DateTime end, string place, bool teams, string attendees, CancellationToken ct = default)
    {
        if (a.Provider == "microsoft")
        {
            var body = new JsonObject
            {
                ["subject"] = title,
                ["start"] = new JsonObject { ["dateTime"] = Iso(start), ["timeZone"] = "UTC" },
                ["end"] = new JsonObject { ["dateTime"] = Iso(end), ["timeZone"] = "UTC" },
                ["location"] = new JsonObject { ["displayName"] = place },
            };
            var att = new JsonArray();
            foreach (var mail in attendees.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                att.Add(new JsonObject { ["emailAddress"] = new JsonObject { ["address"] = mail }, ["type"] = "required" });
            if (att.Count > 0) body["attendees"] = att;
            if (teams)
            {
                body["isOnlineMeeting"] = true;
                body["onlineMeetingProvider"] = "teamsForBusiness";
            }
            using var doc = await PostAsync(a, "https://graph.microsoft.com/v1.0/me/events", body, ct);
            var join = Str(doc.RootElement, "onlineMeeting", "joinUrl");
            return teams && join.Length == 0
                ? "Rendez-vous créé (ce compte Microsoft ne permet pas les réunions Teams automatiques)"
                : teams ? "Réunion Teams créée et invitations envoyées" : "Rendez-vous créé dans l'agenda " + a.Name;
        }
        if (a.Provider == "google")
        {
            var body = new JsonObject
            {
                ["summary"] = title,
                ["location"] = place,
                ["start"] = new JsonObject { ["dateTime"] = Iso(start) + "Z" },
                ["end"] = new JsonObject { ["dateTime"] = Iso(end) + "Z" },
            };
            var att = new JsonArray();
            foreach (var mail in attendees.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                att.Add(new JsonObject { ["email"] = mail });
            if (att.Count > 0) body["attendees"] = att;
            using var doc = await PostAsync(a, "https://www.googleapis.com/calendar/v3/calendars/primary/events?sendUpdates=all", body, ct);
            return teams ? "Rendez-vous créé dans Google Agenda (les réunions Teams se créent avec un compte Microsoft 365)" : "Rendez-vous créé dans l'agenda " + a.Name;
        }
        throw new InvalidOperationException("ce compte n'a pas d'agenda en ligne");
    }

    // ---------- Contacts ----------

    public static async Task<List<Contact>> ContactsAsync(MailAccount a, CancellationToken ct = default)
    {
        var list = new List<Contact>();
        if (a.Provider == "microsoft")
        {
            using var doc = await GetAsync(a, "https://graph.microsoft.com/v1.0/me/contacts?$top=500&$select=displayName,emailAddresses,mobilePhone,businessPhones,companyName,jobTitle", ct);
            foreach (var c in doc.RootElement.GetProperty("value").EnumerateArray())
            {
                var email = c.TryGetProperty("emailAddresses", out var em) && em.GetArrayLength() > 0 ? Str(em[0], "address") : "";
                var phone = Str(c, "mobilePhone");
                if (phone.Length == 0 && c.TryGetProperty("businessPhones", out var bp) && bp.GetArrayLength() > 0) phone = bp[0].GetString() ?? "";
                list.Add(new Contact { Name = Str(c, "displayName"), Email = email, Phone = phone, Company = Str(c, "companyName"), Role = Str(c, "jobTitle"), Source = "Microsoft" });
            }
        }
        else if (a.Provider == "google")
        {
            using var doc = await GetAsync(a, "https://people.googleapis.com/v1/people/me/connections?personFields=names,emailAddresses,phoneNumbers,organizations&pageSize=1000", ct);
            if (doc.RootElement.TryGetProperty("connections", out var cs))
                foreach (var c in cs.EnumerateArray())
                {
                    string First(string arr, string field) => c.TryGetProperty(arr, out var x) && x.GetArrayLength() > 0 ? Str(x[0], field) : "";
                    list.Add(new Contact
                    {
                        Name = First("names", "displayName"), Email = First("emailAddresses", "value"), Phone = First("phoneNumbers", "value"),
                        Company = First("organizations", "name"), Role = First("organizations", "title"), Source = "Google",
                    });
                }
        }
        list.RemoveAll(c => string.IsNullOrWhiteSpace(c.Name) && string.IsNullOrWhiteSpace(c.Email));
        foreach (var c in list) if (string.IsNullOrWhiteSpace(c.Name)) c.Name = c.Email;
        return list;
    }
}
