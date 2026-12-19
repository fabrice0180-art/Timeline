using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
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
    /// <summary>« imap » (mot de passe), « microsoft » ou « google » (connexion par la page du fournisseur).</summary>
    [ObservableProperty] private string _provider = "imap";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonIgnore] public IBrush Brush => SolidColorBrush.Parse(string.IsNullOrWhiteSpace(Color) ? "#0E7C86" : Color);
    [JsonIgnore] public bool IsOAuth => Provider == "microsoft" || Provider == "google";
    [JsonIgnore] public string Summary => Provider switch
    {
        "microsoft" => "Microsoft 365 / Outlook.com · courrier, agenda et contacts",
        "google" => "Google · Gmail, agenda et contacts",
        _ => (IncomingKind == IncomingKind.Imap ? "IMAP " : "POP ") + IncomingHost + " · SMTP " + SmtpHost,
    };
}

public class AttachmentInfo
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public long Size { get; set; }
    [JsonIgnore] public string Label => Name + "  ·  " + (Size >= 1048576 ? (Size / 1048576.0).ToString("0.0") + " Mo" : Math.Max(1, Size / 1024) + " Ko");
}

public partial class Mail : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string From { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string To { get; set; } = "";
    public string Organization { get; set; } = "";
    public string Account { get; set; } = "";
    public string AccountId { get; set; } = "";
    [JsonIgnore] public IBrush AccountBrush { get; set; } = Brushes.Teal;
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string Time { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Now;
    public string? Attachment { get; set; }
    public List<AttachmentInfo> Attachments { get; set; } = new();
    public string Category { get; set; } = "";

    // Emplacement sur le serveur (IMAP) : sert à marquer lu, déplacer et supprimer sur le serveur
    public string ServerFolder { get; set; } = "";
    public uint ServerUid { get; set; }
    public string MessageId { get; set; } = "";

    [ObservableProperty] private string _folder = "Boîte de réception";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Weight))] [NotifyPropertyChangedFor(nameof(Dot))]
    private bool _unread = true;
    [ObservableProperty] private bool _flagged;

    // Sécurité
    public bool IsPhishing { get; set; }
    public bool IsSpam { get; set; }
    public string[] SecurityReasons { get; set; } = Array.Empty<string>();

    // Assistant IA : réponse préparée, à valider ou corriger avant envoi
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AiTitle))] private string? _aiKind;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAiSummary))] private string? _aiSummary;
    public List<string> AiTasks { get; set; } = new();
    [JsonIgnore] public bool HasAiSummary => !string.IsNullOrWhiteSpace(AiSummary);
    /// <summary>Quelle IA a traité le mail, et pourquoi (affiché sous la réponse préparée).</summary>
    [ObservableProperty] private string _aiEngineLabel = "";
    [JsonIgnore] public bool HasAiTasks => AiTasks.Count > 0;
    public void NotifyAi() { OnPropertyChanged(nameof(AiTasks)); OnPropertyChanged(nameof(HasAiTasks)); OnPropertyChanged(nameof(AiTasksText)); }
    [JsonIgnore] public string AiTasksText => string.Join("\n", AiTasks.Select(t => "• " + t));
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAi))] [NotifyPropertyChangedFor(nameof(AiPending))] private string? _aiDraft;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AiStatusLabel))] [NotifyPropertyChangedFor(nameof(AiPending))]
    private string _aiStatus = "pending";

    [JsonIgnore] public bool HasAi => AiDraft != null;
    [JsonIgnore] public string AiTitle => "L'IA a préparé une réponse · " + AiKind;
    [JsonIgnore] public bool AiPending => HasAi && AiStatus == "pending";
    [JsonIgnore] public string AiStatusLabel => AiStatus switch
    {
        "sent" => "Validé et envoyé",
        "rejected" => "Rejeté",
        _ => "À valider",
    };

    [JsonIgnore] public FontWeight Weight => Unread ? FontWeight.Bold : FontWeight.Normal;
    [JsonIgnore] public IBrush Dot => Unread ? new SolidColorBrush(Color.Parse("#0E7C86")) : Brushes.Transparent;
    [JsonIgnore] public bool HasAttachment => Attachments.Count > 0 || Attachment != null;
    [JsonIgnore] public bool HasFiles => Attachments.Count > 0;
    [JsonIgnore] public bool HasDemoAttachment => Attachments.Count == 0 && Attachment != null;
    [JsonIgnore] public string Initials
    {
        get
        {
            var parts = From.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
        }
    }
    [JsonIgnore] public string Preview => Body.Replace("\n", " ").Length > 110 ? Body.Replace("\n", " ")[..110] + "…" : Body.Replace("\n", " ");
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
    /// <summary>Vide pour un contact local, sinon « Microsoft » ou « Google ».</summary>
    [ObservableProperty] private string _source = "";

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
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public string Time { get; set; } = "";
    public string Title { get; set; } = "";
    public string Place { get; set; } = "";
    public bool Teams { get; set; }
    public string JoinUrl { get; set; } = "";
    public string Source { get; set; } = "";
    public string TeamsLabel => Teams ? "Réunion Teams" : string.IsNullOrEmpty(JoinUrl) ? Place : "Réunion en ligne";
    public bool CanJoin => Teams || !string.IsNullOrEmpty(JoinUrl);
}

/// <summary>Règle de classement : si l'expéditeur ou l'objet contient un texte, ranger dans un dossier.</summary>
public class FilingRule
{
    public string Field { get; set; } = "Expéditeur";
    public string Contains { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Label => "Si " + Field.ToLowerInvariant() + " contient « " + Contains + " » → " + Folder;
}

public class CalendarDay
{
    public DateTime Date { get; set; }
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
