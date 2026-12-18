using System;
using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Timeline.Models;

public enum MailSecurity { Ssl, StartTls, None }

public enum IncomingKind { Imap, Pop3 }

/// <summary>Un compte de messagerie. Le mot de passe n'est jamais ici : il est dans le coffre-fort du système.</summary>
public partial class MailAccount : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _userName = "";
    [ObservableProperty] private IncomingKind _incomingKind = IncomingKind.Imap;
    [ObservableProperty] private string _incomingHost = "";
    [ObservableProperty] private int _incomingPort = 993;
    [ObservableProperty] private MailSecurity _incomingSecurity = MailSecurity.Ssl;
    [ObservableProperty] private string _smtpHost = "";
    [ObservableProperty] private int _smtpPort = 465;
    [ObservableProperty] private MailSecurity _smtpSecurity = MailSecurity.Ssl;
    [ObservableProperty] private string _color = "#0E7C86";
    [ObservableProperty] private bool _leaveOnServer = true;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonIgnore] public IBrush Brush => SolidColorBrush.Parse(string.IsNullOrWhiteSpace(Color) ? "#0E7C86" : Color);
    [JsonIgnore] public string Summary => (IncomingKind == IncomingKind.Imap ? "IMAP " : "POP ") + IncomingHost + " · SMTP " + SmtpHost;
}

public partial class Mail : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string From { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string Organization { get; set; } = "";
    public string Account { get; set; } = "";
    public IBrush AccountBrush { get; set; } = Brushes.Teal;
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string Time { get; set; } = "";
    public string? Attachment { get; set; }
    public string Category { get; set; } = "";

    [ObservableProperty] private string _folder = "Boîte de réception";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Weight))] [NotifyPropertyChangedFor(nameof(Dot))]
    private bool _unread = true;
    [ObservableProperty] private bool _flagged;

    // Sécurité
    public bool IsPhishing { get; set; }
    public bool IsSpam { get; set; }
    public string[] SecurityReasons { get; set; } = Array.Empty<string>();

    // Assistant IA : réponse préparée, à valider ou corriger avant envoi
    public string? AiKind { get; set; }
    public string? AiSummary { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAi))] [NotifyPropertyChangedFor(nameof(AiPending))] private string? _aiDraft;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AiStatusLabel))] [NotifyPropertyChangedFor(nameof(AiPending))]
    private string _aiStatus = "pending";

    public bool HasAi => AiDraft != null;
    public string AiTitle => "L'IA a préparé une réponse · " + AiKind;
    public bool AiPending => HasAi && AiStatus == "pending";
    public string AiStatusLabel => AiStatus switch
    {
        "sent" => "Validé et envoyé",
        "rejected" => "Rejeté",
        _ => "À valider",
    };

    public FontWeight Weight => Unread ? FontWeight.Bold : FontWeight.Normal;
    public IBrush Dot => Unread ? new SolidColorBrush(Color.Parse("#0E7C86")) : Brushes.Transparent;
    public bool HasAttachment => Attachment != null;
    public string Initials
    {
        get
        {
            var parts = From.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
        }
    }
    public string Preview => Body.Replace("\n", " ").Length > 110 ? Body.Replace("\n", " ")[..110] + "…" : Body.Replace("\n", " ");
}

public partial class Folder : ObservableObject
{
    public string Path { get; set; } = "";
    public string[] Keywords { get; set; } = Array.Empty<string>();
    public int Depth => Path.Split('/').Length - 1;
    public string Name => Path.Contains('/') ? Path[(Path.LastIndexOf('/') + 1)..] : Path;
    public Avalonia.Thickness Indent => new(10 + Depth * 16, 0, 0, 0);
    [ObservableProperty] private int _count;
    public override string ToString() => Path;
}

public partial class Contact : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Initials))] private string _name = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _company = "";
    [ObservableProperty] private string _role = "";
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private bool _favorite;

    [JsonIgnore]
    public string Initials
    {
        get
        {
            var p = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return p.Length switch { 0 => "?", 1 => p[0][..1].ToUpperInvariant(), _ => (p[0][..1] + p[^1][..1]).ToUpperInvariant() };
        }
    }
}

public partial class TaskItem : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TitleOpacity))] private bool _done;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _due = "";
    [ObservableProperty] private string _priority = "Normale";
    [ObservableProperty] private string _assignee = "Moi";
    [ObservableProperty] private string _fromMail = "";

    [JsonIgnore] public double TitleOpacity => Done ? 0.45 : 1.0;
}

public class CalendarEvent
{
    public int Day { get; set; }
    public string Time { get; set; } = "";
    public string Title { get; set; } = "";
    public string Place { get; set; } = "";
    public bool Teams { get; set; }
    public string TeamsLabel => Teams ? "Réunion Teams" : Place;
}

public class CalendarDay
{
    public string Label { get; set; } = "";
    public bool IsToday { get; set; }
    public ObservableCollection<CalendarEvent> Events { get; } = new();
    public IBrush HeaderBrush => IsToday ? new SolidColorBrush(Color.Parse("#0E7C86")) : new SolidColorBrush(Color.Parse("#5A6B80"));
}

public class FilingChoice
{
    public Folder Folder { get; set; } = new();
    public int Percent { get; set; }
    public string Reason { get; set; } = "";
    public string Label => Folder.Path + "  ·  " + Percent + " %";
}
