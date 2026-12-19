using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Timeline.Models;
using Timeline.Services;

namespace Timeline.ViewModels;

public partial class NavItem : ObservableObject
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public Avalonia.Thickness Indent { get; init; } = new(10, 0, 0, 0);
    [ObservableProperty] private int _count;
    public bool HasCount => Count > 0;
    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(HasCount));
}

public partial class MainViewModel : ObservableObject
{
    public const string Inbox = MailService.Inbox;
    public const string Sent = MailService.Sent;
    public const string Junk = MailService.Junk;
    public const string QueueKey = "@queue";
    public const string FlaggedKey = "@suivi";

    public string Title => AppInfo.FullName;
    public string ProductName => AppInfo.Product;
    public string VersionLabel => AppInfo.FullName + " · par " + AppInfo.Publisher;

    public ObservableCollection<MailAccount> Accounts { get; } = new();
    public List<Mail> AllMails { get; } = new();
    public ObservableCollection<Folder> ArchiveFolders { get; } = new();
    public ObservableCollection<NavItem> Nav { get; } = new();
    public ObservableCollection<Mail> Mails { get; } = new();
    public ObservableCollection<Contact> Contacts { get; } = new();
    public ObservableCollection<TaskItem> Tasks { get; } = new();
    public ObservableCollection<CalendarDay> Week { get; } = new();
    public ObservableCollection<FilingRule> Rules { get; } = new();
    public Dictionary<string, string> RememberedFiling { get; } = new();

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private Mail? _selectedMail;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "Prêt";
    [ObservableProperty] private bool _isMail = true;
    [ObservableProperty] private bool _autoFile = true;
    [ObservableProperty] private bool _doNotDisturb;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _aiBusy;
    [ObservableProperty] private bool _oofOn;
    [ObservableProperty] private string _oofMessage = "Bonjour,\n\nJe suis absent et je lirai votre message à mon retour.\n\nCordialement,";
    [ObservableProperty] private string _signature = "Cordialement,\nFabrice M.";
    [ObservableProperty] private string _listTitle = Inbox;
    /// <summary>Des mails non lus attendent : l'icône du logiciel affiche sa pastille.</summary>
    [ObservableProperty] private bool _hasUnread;

    // Réglages
    [ObservableProperty] private string _microsoftClientId = "";
    [ObservableProperty] private string _googleClientId = "";
    [ObservableProperty] private string _googleClientSecret = "";
    [ObservableProperty] private string _aiModel = "claude-sonnet-5-5";
    [ObservableProperty] private bool _autoAi;
    /// <summary>« gemini » : gratuite en ligne (rapide) ; « local » : gratuite sur l'ordinateur ; « claude » : payante en ligne.</summary>
    [ObservableProperty] private string _aiEngine = "auto";
    [ObservableProperty] private string _localModel = "qwen2.5:7b";

    // Agenda
    [ObservableProperty] private DateTime _weekStart = MondayOf(DateTime.Today);
    [ObservableProperty] private string _weekLabel = "";
    [ObservableProperty] private string _calendarNote = "";

    public bool IsCalendar => !IsMail;
    public bool HasMail => SelectedMail != null;
    public bool NoMail => SelectedMail == null;
    public bool NoAccount => Accounts.Count == 0;
    public bool CanAi => SelectedMail != null && !AiBusy;
    public string AutoFileLabel => AutoFile ? "Classement auto : activé" : "Classement auto : désactivé";
    public string OofBanner => "Réponses automatiques activées : " + OofMessage.Split('\n').FirstOrDefault(l => l.Trim().Length > 0);
    public string MyName => Signature.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "moi";

    /// <summary>La vue ouvre la fenêtre « Où classer ce message ? ».</summary>
    public event Action<Mail, List<FilingChoice>>? FilingRequested;
    /// <summary>La vue affiche l'alerte en bas à droite de l'écran.</summary>
    public event Action<Mail>? NewMailArrived;
    /// <summary>La vue ouvre l'adresse (Teams, etc.) avec le navigateur ou l'application du système.</summary>
    public event Action<string>? OpenUrlRequested;
    /// <summary>La vue ouvre ou enregistre une pièce jointe.</summary>
    public event Action<AttachmentInfo, bool>? AttachmentRequested;

    private readonly HashSet<string> _askedFiling = new();
    private readonly Queue<Mail> _demoIncoming = new();
    private readonly DispatcherTimer _timer;
    private readonly HashSet<string> _contactsSynced = new();
    private bool _firstSync = true;

    public MainViewModel()
    {
        var data = Storage.Load();
        foreach (var f in DemoData.Folders()) ArchiveFolders.Add(f);
        if (data != null)
        {
            foreach (var a in data.Accounts) Accounts.Add(a);
            foreach (var c in data.Contacts) Contacts.Add(c);
            foreach (var t in data.Tasks) Tasks.Add(t);
            foreach (var r in data.Rules) Rules.Add(r);
            foreach (var kv in data.RememberedFiling) RememberedFiling[kv.Key] = kv.Value;
            foreach (var p in data.ExtraFolders) if (ArchiveFolders.All(x => x.Path != p)) ArchiveFolders.Add(new Folder { Path = p });
            OofOn = data.OofOn;
            if (!string.IsNullOrWhiteSpace(data.OofMessage)) OofMessage = data.OofMessage;
            if (!string.IsNullOrWhiteSpace(data.Signature)) Signature = data.Signature;
            AutoFile = data.AutoFile;
            MicrosoftClientId = data.MicrosoftClientId;
            GoogleClientId = data.GoogleClientId;
            GoogleClientSecret = data.GoogleClientSecret;
            if (!string.IsNullOrWhiteSpace(data.AiModel)) AiModel = data.AiModel;
            AutoAi = data.AutoAi;
            // Depuis la 1.13, Timeline choisit l'IA tout seul (passage unique en mode automatique)
            AiEngine = data.AiAutoChosen && !string.IsNullOrWhiteSpace(data.AiEngine) ? data.AiEngine : "auto";
            if (!string.IsNullOrWhiteSpace(data.LocalModel)) LocalModel = data.LocalModel;
        }
        ApplyOAuthSettings();
        ApplyAiSettings();
        if (data == null || data.Contacts.Count == 0) foreach (var c in DemoData.Contacts()) Contacts.Add(c);
        if (data == null || data.Tasks.Count == 0) foreach (var t in DemoData.Tasks()) Tasks.Add(t);

        if (Accounts.Count == 0)
        {
            AllMails.AddRange(DemoData.Mails());
            foreach (var m in DemoData.Incoming()) _demoIncoming.Enqueue(m);
            Status = "Démonstration : ajoutez votre compte (Fichier › Ajouter un compte) pour recevoir vos vrais mails";
        }
        else
        {
            // Copie locale : les mails s'affichent tout de suite, la synchronisation suit
            foreach (var m in Storage.LoadMails())
            {
                var acc = Accounts.FirstOrDefault(a => a.Id == m.AccountId);
                if (acc == null) continue;
                m.AccountBrush = acc.Brush;
                AllMails.Add(m);
                if (m.Folder.StartsWith("Archives/", StringComparison.Ordinal) && ArchiveFolders.All(f => f.Path != m.Folder))
                    ArchiveFolders.Add(new Folder { Path = m.Folder });
            }
        }

        BuildNav();
        SelectedNav = Nav.First();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Accounts.Count > 0 ? 300 : 20) };
        _timer.Tick += (_, _) => DeliverDemo();
        _timer.Start();

        _ = LoadWeekAsync();
        if (Accounts.Count > 0) _ = SendReceiveAsync();
    }

    public MailAccount? AccountOf(Mail m) => Accounts.FirstOrDefault(a => a.Id == m.AccountId);

    public void ApplyOAuthSettings()
    {
        OAuthService.MicrosoftClientId = MicrosoftClientId.Trim();
        OAuthService.GoogleClientId = GoogleClientId.Trim();
        OAuthService.GoogleClientSecret = GoogleClientSecret.Trim();
    }

    public void ApplyAiSettings()
    {
        AiService.Engine = AiEngine is "claude" or "gemini" or "local" ? AiEngine : "auto";
        AiService.LocalModel = string.IsNullOrWhiteSpace(LocalModel) ? "qwen2.5:7b" : LocalModel.Trim();
    }

    partial void OnAiEngineChanged(string value) { ApplyAiSettings(); OnPropertyChanged(nameof(AiIsOnline)); }
    partial void OnLocalModelChanged(string value) => ApplyAiSettings();

    // ---------- Navigation ----------

    private void BuildNav()
    {
        var keep = SelectedNav?.Key;
        Nav.Clear();
        Nav.Add(new NavItem { Key = Inbox, Label = Inbox });
        Nav.Add(new NavItem { Key = QueueKey, Label = "À valider (IA)" });
        Nav.Add(new NavItem { Key = FlaggedKey, Label = "Suivis" });
        Nav.Add(new NavItem { Key = Sent, Label = Sent });
        Nav.Add(new NavItem { Key = Junk, Label = Junk });
        foreach (var f in ArchiveFolders.OrderBy(f => f.Path, StringComparer.CurrentCulture))
            Nav.Add(new NavItem { Key = f.Path, Label = f.Name, Indent = f.Indent });
        RefreshCounts();
        if (keep != null) SelectedNav = Nav.FirstOrDefault(n => n.Key == keep) ?? Nav.First();
    }

    private void EnsureFolders(IEnumerable<string> paths)
    {
        var changed = false;
        foreach (var p in paths)
        {
            if (!p.StartsWith("Archives/", StringComparison.Ordinal)) continue;
            // Ajoute aussi les dossiers parents (Archives/Clients pour Archives/Clients/Orion)
            var parts = p.Split('/');
            for (var i = 2; i <= parts.Length; i++)
            {
                var sub = string.Join('/', parts.Take(i));
                if (ArchiveFolders.All(f => f.Path != sub)) { ArchiveFolders.Add(new Folder { Path = sub }); changed = true; }
            }
        }
        if (changed) BuildNav();
    }

    private void RefreshCounts()
    {
        foreach (var n in Nav)
        {
            n.Count = n.Key switch
            {
                QueueKey => AllMails.Count(m => m.AiPending),
                FlaggedKey => AllMails.Count(m => m.Flagged),
                _ => AllMails.Count(m => m.Folder == n.Key && m.Unread),
            };
        }
        HasUnread = AllMails.Any(m => m.Folder == Inbox && m.Unread);
    }

    partial void OnSelectedNavChanged(NavItem? value) => Refresh();
    partial void OnSearchChanged(string value) => Refresh();
    partial void OnAutoFileChanged(bool value) { OnPropertyChanged(nameof(AutoFileLabel)); Save(); }
    partial void OnIsMailChanged(bool value) => OnPropertyChanged(nameof(IsCalendar));
    partial void OnOofMessageChanged(string value) => OnPropertyChanged(nameof(OofBanner));
    partial void OnAiBusyChanged(bool value) => OnPropertyChanged(nameof(CanAi));

    public void Refresh()
    {
        var key = SelectedNav?.Key ?? Inbox;
        ListTitle = SelectedNav?.Label ?? Inbox;
        IEnumerable<Mail> q = key switch
        {
            QueueKey => AllMails.Where(m => m.AiPending),
            FlaggedKey => AllMails.Where(m => m.Flagged),
            _ => AllMails.Where(m => m.Folder == key),
        };
        var words = Filer.Norm(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            q = AllMails.Where(m => words.All(w => Filer.Norm(m.From + " " + m.FromEmail + " " + m.Subject + " " + m.Body + " " + m.Organization + " " + m.Attachment).Contains(w)));
            ListTitle = "Résultats pour « " + Search.Trim() + " »";
        }
        var current = SelectedMail;
        Mails.Clear();
        foreach (var m in q.OrderByDescending(m => m.Date)) Mails.Add(m);
        if (current != null && !Mails.Contains(current)) SelectedMail = null;
        RefreshCounts();
    }

    partial void OnSelectedMailChanged(Mail? oldValue, Mail? newValue)
    {
        OnPropertyChanged(nameof(HasMail));
        OnPropertyChanged(nameof(NoMail));
        OnPropertyChanged(nameof(CanAi));
        OnPropertyChanged(nameof(CanForceOnline));
        if (newValue != null && newValue.Unread)
        {
            newValue.Unread = false;
            RefreshCounts();
            var acc = AccountOf(newValue);
            if (acc != null) _ = Server(() => MailService.MarkSeenAsync(acc, newValue, true), null);
        }
        // Une fois le mail lu et quitté, il part dans son dossier d'archivage.
        if (oldValue != null && AutoFile && oldValue.Folder == Inbox && !oldValue.Unread)
            Dispatcher.UIThread.Post(() => TryFile(oldValue, false));
    }

    /// <summary>Lance une action sur le serveur sans bloquer la fenêtre ; une erreur s'affiche dans la barre d'état.</summary>
    private async Task Server(Func<Task> action, string? done)
    {
        try
        {
            await action();
            if (done != null) Status = done;
        }
        catch (Exception ex)
        {
            Status = "Serveur : " + MailService.Explain(ex);
        }
    }

    // ---------- Classement ----------

    public void TryFile(Mail m, bool userAsked)
    {
        if (m.IsPhishing || m.IsSpam || m.AiPending) { if (userAsked) Status = "Ce message attend une action (sécurité ou validation IA) avant d'être classé"; return; }
        if (!userAsked && _askedFiling.Contains(m.Id)) return;
        var choices = Filer.Suggest(m, ArchiveFolders, RememberedFiling, Rules);
        if (!userAsked && choices.Count > 0 && choices[0].Percent >= Filer.SureThreshold)
        {
            MoveTo(m, choices[0].Folder.Path, false);
            Status = "Classé automatiquement dans « " + choices[0].Folder.Path + " » (" + choices[0].Reason + ")";
            return;
        }
        _askedFiling.Add(m.Id);
        FilingRequested?.Invoke(m, choices);
    }

    public void MoveTo(Mail m, string folderPath, bool remember)
    {
        EnsureFolders(new[] { folderPath });
        m.Folder = folderPath;
        if (remember && !string.IsNullOrEmpty(m.FromEmail)) RememberedFiling[m.FromEmail.ToLowerInvariant()] = folderPath;
        var acc = AccountOf(m);
        if (acc != null)
            _ = Server(async () =>
            {
                var newId = await MailService.MoveAsync(acc, m, folderPath);
                if (newId != null) m.Id = newId;
                SaveMailsSoon();
            }, null);
        Refresh();
        Save();
    }

    [RelayCommand]
    private void FileSelected()
    {
        if (SelectedMail != null) TryFile(SelectedMail, true);
    }

    // ---------- IA : analyser, valider, corriger, rejeter ----------

    /// <summary>L'IA lit le mail et ses documents joints, résume et prépare la réponse.</summary>
    [RelayCommand]
    private async Task AnalyzeSelectedAsync()
    {
        var m = SelectedMail;
        if (m == null) return;
        await AnalyzeAsync(m, true);
    }

    /// <summary>Pour un mail confidentiel : l'IA de l'ordinateur, même si l'IA en ligne est choisie par défaut.</summary>
    [RelayCommand]
    private async Task AnalyzeLocalAsync()
    {
        var m = SelectedMail;
        if (m == null) return;
        await AnalyzeAsync(m, true, "local");
    }

    public bool AiIsOnline => AiEngine != "local";

    private async Task AnalyzeAsync(Mail m, bool userAsked, string? forceEngine = null)
    {
        AiBusy = true;
        try
        {
            var engine = forceEngine;
            var label = "";
            if (engine == null && AiEngine == "auto")
            {
                var clientFolder = m.Folder.StartsWith("Archives/Clients", StringComparison.OrdinalIgnoreCase)
                    || Filer.Suggest(m, ArchiveFolders, RememberedFiling, Rules).Any(c => c.Percent >= Filer.SureThreshold && c.Folder.Path.StartsWith("Archives/Clients", StringComparison.OrdinalIgnoreCase));
                var (chosen, reason) = await AiService.ChooseAsync(m, clientFolder);
                if (chosen == null)
                {
                    if (userAsked) { Status = reason; PendingOnlineMail = m; }
                    return;
                }
                engine = chosen;
                label = reason;
            }
            else if (engine == null)
            {
                if (!AiService.IsReady)
                {
                    if (userAsked) Status = "Aucune IA n'est encore prête : Fichier › Intelligence artificielle";
                    return;
                }
                engine = AiService.Engine;
            }
            if (label.Length == 0)
                label = engine switch { "local" => "Traité sur votre ordinateur (confidentiel)", "gemini" => "Traité par Gemini, gratuit et rapide", _ => "Traité par Claude" };

            if (userAsked) Status = label.Replace("Traité", "Lecture en cours :") + (m.Attachments.Count > 0 ? ", documents joints compris" : "") + "…";
            var r = await AiService.AnalyzeAsync(m, AiModel, Signature, MyName, default, engine);
            m.AiKind = r.Kind;
            m.AiSummary = r.Summary;
            m.AiTasks = r.Tasks;
            m.AiStatus = "pending";
            m.AiEngineLabel = label;
            m.AiDraft = r.NeedsReply && r.Draft.Trim().Length > 0 ? r.Draft.Trim() : null;
            m.NotifyAi();
            if (userAsked) Status = m.AiDraft != null ? "Réponse préparée : relisez, corrigez puis validez" : "Résumé prêt : aucune réponse n'est nécessaire selon l'IA";
            Refresh();
            SaveMailsSoon();
        }
        catch (Exception ex)
        {
            Status = "IA : " + ex.Message;
        }
        finally
        {
            AiBusy = false;
        }
    }

    /// <summary>Mail sensible que l'IA du PC n'a pas pu traiter : vous pouvez l'envoyer quand même à l'IA en ligne.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanForceOnline))] private Mail? _pendingOnlineMail;
    public bool CanForceOnline => PendingOnlineMail != null && PendingOnlineMail == SelectedMail && AiService.HasGeminiKey;

    [RelayCommand]
    private async Task ForceOnlineAsync()
    {
        var m = SelectedMail;
        if (m == null) return;
        PendingOnlineMail = null;
        await AnalyzeAsync(m, true, "gemini");
    }

    [RelayCommand]
    private void AddAiTasks()
    {
        var m = SelectedMail;
        if (m == null || m.AiTasks.Count == 0) return;
        foreach (var t in m.AiTasks) Tasks.Insert(0, new TaskItem { Title = t, Due = "", FromMail = m.Subject });
        Status = m.AiTasks.Count + " tâche(s) ajoutée(s) depuis le mail";
        Save();
    }

    [RelayCommand]
    private async Task ValidateAiAsync()
    {
        var m = SelectedMail;
        if (m?.AiDraft == null) return;
        var acc = AccountOf(m);
        try
        {
            if (acc != null)
            {
                Status = "Envoi de la réponse…";
                await MailService.SendAsync(acc, m.FromEmail, "", Re(m.Subject), Markup.ToPlain(m.AiDraft),
                    Markup.HasFormatting(m.AiDraft) ? Markup.ToHtml(m.AiDraft) : null, Array.Empty<string>(), false);
            }
            m.AiStatus = "sent";
            AllMails.Add(new Mail
            {
                From = "Moi", Subject = Re(m.Subject), Body = m.AiDraft, Time = DateTime.Now.ToString("HH:mm"), Date = DateTime.Now,
                Account = m.Account, AccountId = m.AccountId, AccountBrush = m.AccountBrush, Folder = Sent, Unread = false,
            });
            Status = "Réponse validée par vous et envoyée à " + m.From;
            Refresh();
            SaveMailsSoon();
        }
        catch (Exception ex)
        {
            Status = "Envoi impossible : " + MailService.Explain(ex);
        }
    }

    public static string Re(string subject) => subject.StartsWith("RE:", StringComparison.OrdinalIgnoreCase) ? subject : "RE: " + subject;

    [RelayCommand]
    private void RejectAi()
    {
        if (SelectedMail?.AiDraft == null) return;
        SelectedMail.AiStatus = "rejected";
        Status = "Proposition rejetée : rien n'a été envoyé";
        Refresh();
    }

    // ---------- Pièces jointes ----------

    [RelayCommand] private void OpenAttachment(AttachmentInfo? a) { if (a != null) AttachmentRequested?.Invoke(a, false); }
    [RelayCommand] private void SaveAttachment(AttachmentInfo? a) { if (a != null) AttachmentRequested?.Invoke(a, true); }

    // ---------- Sécurité ----------

    [RelayCommand]
    private void DeletePhishing()
    {
        if (SelectedMail == null) return;
        var m = SelectedMail;
        Remove(m);
        Status = "Message frauduleux supprimé et expéditeur bloqué";
    }

    private void Remove(Mail m)
    {
        AllMails.Remove(m);
        if (SelectedMail == m) SelectedMail = null;
        var acc = AccountOf(m);
        if (acc != null) _ = Server(() => MailService.DeleteAsync(acc, m), null);
        Refresh();
        SaveMailsSoon();
    }

    [RelayCommand]
    private void NotSpam()
    {
        if (SelectedMail == null) return;
        var m = SelectedMail;
        m.IsSpam = false;
        m.IsPhishing = false;
        SelectedMail = null;
        MoveTo(m, Inbox, false);
        Status = "Remis dans la boîte de réception ; l'expéditeur est approuvé";
    }

    [RelayCommand]
    private void ToggleFlag()
    {
        var m = SelectedMail;
        if (m == null) return;
        m.Flagged = !m.Flagged;
        var acc = AccountOf(m);
        if (acc != null) _ = Server(() => MailService.SetFlaggedAsync(acc, m, m.Flagged), null);
        RefreshCounts();
    }

    [RelayCommand]
    private void MarkUnread()
    {
        var m = SelectedMail;
        if (m == null) return;
        SelectedMail = null;
        m.Unread = true;
        var acc = AccountOf(m);
        if (acc != null) _ = Server(() => MailService.MarkSeenAsync(acc, m, false), null);
        Refresh();
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedMail == null) return;
        Remove(SelectedMail);
        Status = "Message supprimé (corbeille du serveur)";
    }

    [RelayCommand] private void ShowMail() => IsMail = true;
    [RelayCommand] private void ShowCalendar() => IsMail = false;
    [RelayCommand] private void ToggleAutoFile() => AutoFile = !AutoFile;
    [RelayCommand] private void ToggleDnd() { DoNotDisturb = !DoNotDisturb; Status = DoNotDisturb ? "Ne pas déranger : alertes masquées" : "Alertes réactivées"; }
    [RelayCommand] private void OpenTeams() => OpenUrlRequested?.Invoke("https://teams.microsoft.com/");
    [RelayCommand] private void JoinEvent(CalendarEvent? e) => OpenUrlRequested?.Invoke(string.IsNullOrEmpty(e?.JoinUrl) ? "https://teams.microsoft.com/" : e!.JoinUrl);

    // ---------- Réception ----------

    private void DeliverDemo()
    {
        if (Accounts.Count > 0)
        {
            _ = SendReceiveAsync();
            _timer.Interval = TimeSpan.FromMinutes(5);
            return;
        }
        if (_demoIncoming.Count == 0) return;
        var m = _demoIncoming.Dequeue();
        m.Date = DateTime.Now;
        AllMails.Insert(0, m);
        Refresh();
        if (!DoNotDisturb) NewMailArrived?.Invoke(m);
        _timer.Interval = TimeSpan.FromSeconds(45);
    }

    [RelayCommand]
    private async Task SendReceiveAsync()
    {
        if (Accounts.Count == 0) { DeliverDemo(); return; }
        if (Busy) return;
        Busy = true;
        Status = "Synchronisation en cours…";
        var newOnes = new List<Mail>();
        var errors = new List<string>();
        foreach (var a in Accounts.ToList())
        {
            try
            {
                var known = new HashSet<string>(AllMails.Where(m => m.AccountId == a.Id).Select(m => m.Id));
                var r = await MailService.SyncAsync(a, known);
                EnsureFolders(r.Folders);
                foreach (var m in r.Added)
                {
                    AllMails.Add(m);
                    if (m.Unread && m.Folder == Inbox && !_firstSync) newOnes.Add(m);
                }
                AllMails.RemoveAll(m => r.Removed.Contains(m.Id));
                foreach (var m in AllMails.Where(m => r.Flags.ContainsKey(m.Id)))
                {
                    var (unread, flagged) = r.Flags[m.Id];
                    if (m != SelectedMail) m.Unread = unread;
                    m.Flagged = flagged;
                }
            }
            catch (Exception ex)
            {
                errors.Add(a.Name + " : " + MailService.Explain(ex));
            }

            if (a.IsOAuth && !_contactsSynced.Contains(a.Id))
            {
                try
                {
                    var cs = await CloudService.ContactsAsync(a);
                    foreach (var c in cs)
                        if (!Contacts.Any(x => !string.IsNullOrEmpty(c.Email) && x.Email.Equals(c.Email, StringComparison.OrdinalIgnoreCase)))
                            Contacts.Add(c);
                    _contactsSynced.Add(a.Id);
                }
                catch { }
            }
        }
        // Copie locale raisonnable : les 3 000 messages les plus récents
        if (AllMails.Count > 3000)
            foreach (var old in AllMails.OrderByDescending(m => m.Date).Skip(3000).ToList()) AllMails.Remove(old);
        Busy = false;
        _firstSync = false;
        Refresh();
        Status = errors.Count > 0 ? string.Join(" · ", errors) : "À jour · " + DateTime.Now.ToString("HH:mm");
        if (!DoNotDisturb) foreach (var m in newOnes.Take(3)) NewMailArrived?.Invoke(m);
        SaveMailsSoon();
        Save();

        // L'IA prépare d'elle-même les réponses des nouveaux mails (si activé)
        if (AutoAi)
            foreach (var m in newOnes.Take(5))
                await AnalyzeAsync(m, false);
    }

    private DispatcherTimer? _saveTimer;

    private void SaveMailsSoon()
    {
        if (Accounts.Count == 0) return;
        _saveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _saveTimer.Stop();
        _saveTimer.Tick -= SaveMailsNow;
        _saveTimer.Tick += SaveMailsNow;
        _saveTimer.Start();
    }

    private void SaveMailsNow(object? s, EventArgs e)
    {
        _saveTimer?.Stop();
        Storage.SaveMails(AllMails.Where(m => !string.IsNullOrEmpty(m.AccountId)).ToList());
    }

    // ---------- Agenda ----------

    public static DateTime MondayOf(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    [RelayCommand] private Task PrevWeekAsync() { WeekStart = WeekStart.AddDays(-7); return LoadWeekAsync(); }
    [RelayCommand] private Task NextWeekAsync() { WeekStart = WeekStart.AddDays(7); return LoadWeekAsync(); }
    [RelayCommand] private Task ThisWeekAsync() { WeekStart = MondayOf(DateTime.Today); return LoadWeekAsync(); }

    public async Task LoadWeekAsync()
    {
        var fr = new CultureInfo("fr-FR");
        var end = WeekStart.AddDays(7);
        WeekLabel = "Semaine du " + WeekStart.ToString("d MMMM", fr) + " au " + end.AddDays(-1).ToString("d MMMM yyyy", fr);
        var days = Enumerable.Range(0, 7).Select(i => WeekStart.AddDays(i)).Select(d => new CalendarDay
        {
            Date = d, IsToday = d == DateTime.Today,
            Label = fr.TextInfo.ToTitleCase(d.ToString("dddd d", fr)),
        }).ToList();

        var cloud = Accounts.Where(a => a.IsOAuth).ToList();
        if (cloud.Count == 0)
        {
            // Démonstration : rendez-vous d'exemple sur la semaine en cours
            if (WeekStart == MondayOf(DateTime.Today))
                foreach (var d in DemoData.Week().Select((day, i) => (day, i)))
                    foreach (var e in d.day.Events) days[d.i].Events.Add(e);
            CalendarNote = "Exemple : connectez un compte Microsoft 365 ou Google pour voir votre vrai agenda.";
        }
        else
        {
            CalendarNote = "Agenda synchronisé : " + string.Join(", ", cloud.Select(a => a.Name));
            foreach (var a in cloud)
            {
                try
                {
                    foreach (var e in await CloudService.EventsAsync(a, WeekStart, end))
                    {
                        var idx = (e.Start.Date - WeekStart).Days;
                        if (idx >= 0 && idx < 7) days[idx].Events.Add(e);
                    }
                }
                catch (Exception ex)
                {
                    CalendarNote = "Agenda " + a.Name + " : " + ex.Message;
                }
            }
            foreach (var d in days)
            {
                var sorted = d.Events.OrderBy(e => e.Start).ToList();
                d.Events.Clear();
                foreach (var e in sorted) d.Events.Add(e);
            }
        }
        Week.Clear();
        foreach (var d in days) Week.Add(d);
    }

    public async Task<string> CreateEventAsync(MailAccount? a, string title, DateTime start, DateTime end, string place, bool teams, string attendees)
    {
        if (a == null)
        {
            var idx = (start.Date - WeekStart).Days;
            if (idx >= 0 && idx < Week.Count)
                Week[idx].Events.Add(new CalendarEvent { Start = start, End = end, Time = start.ToString("HH:mm"), Title = title, Place = place, Teams = teams });
            return "Démonstration : rendez-vous ajouté à l'agenda d'exemple";
        }
        var msg = await CloudService.CreateEventAsync(a, title, start, end, place, teams, attendees);
        await LoadWeekAsync();
        return msg;
    }

    // ---------- Comptes ----------

    public void AddAccount(MailAccount a, string secret)
    {
        SecretStore.Save(a.Id, secret);
        Accounts.Add(a);
        if (Accounts.Count == 1)
        {
            // On quitte la démonstration
            AllMails.RemoveAll(m => string.IsNullOrEmpty(m.AccountId));
            _demoIncoming.Clear();
            _timer.Interval = TimeSpan.FromMinutes(5);
        }
        OnPropertyChanged(nameof(NoAccount));
        Save();
        Refresh();
        _ = SendReceiveAsync();
        if (a.IsOAuth) _ = LoadWeekAsync();
    }

    public void RemoveAccount(MailAccount a)
    {
        SecretStore.Delete(a.Id);
        Accounts.Remove(a);
        AllMails.RemoveAll(m => m.AccountId == a.Id);
        OnPropertyChanged(nameof(NoAccount));
        Save();
        Storage.SaveMails(AllMails.Where(m => !string.IsNullOrEmpty(m.AccountId)).ToList());
        Refresh();
        _ = LoadWeekAsync();
    }

    public async Task<string> SendAsync(MailAccount? account, string to, string cc, string subject, string body, bool important, IReadOnlyList<string> attachments)
    {
        var formatted = Markup.HasFormatting(body);
        var plain = formatted ? Markup.ToPlain(body) : body;
        var files = attachments.Select(p => new AttachmentInfo { Name = System.IO.Path.GetFileName(p), Path = p, Size = new System.IO.FileInfo(p).Length }).ToList();
        if (account == null)
        {
            AllMails.Add(new Mail { From = "Moi", Subject = subject, Body = plain, Time = DateTime.Now.ToString("HH:mm"), Date = DateTime.Now, Folder = Sent, Unread = false, Account = "Démonstration", Attachments = files });
            Refresh();
            return "Démonstration : message rangé dans Éléments envoyés (ajoutez un compte pour l'envoyer vraiment)";
        }
        await MailService.SendAsync(account, to, cc, subject, plain, formatted ? Markup.ToHtml(body) : null, attachments, important);
        AllMails.Add(new Mail
        {
            From = "Moi", To = to, Subject = subject, Body = plain, Time = DateTime.Now.ToString("HH:mm"), Date = DateTime.Now, Folder = Sent, Unread = false,
            Account = account.Name, AccountId = account.Id, AccountBrush = account.Brush, Attachments = files,
        });
        Refresh();
        SaveMailsSoon();
        return "Message envoyé à " + to;
    }

    public void AddTaskFromMail(Mail m)
    {
        Tasks.Insert(0, new TaskItem { Title = "Traiter : " + m.Subject, Due = "Cette semaine", FromMail = m.Subject });
        Save();
        Status = "Tâche créée depuis le mail";
    }

    public void Save() => Storage.Save(new Storage.Data
    {
        Accounts = Accounts.ToList(),
        Contacts = Contacts.ToList(),
        Tasks = Tasks.ToList(),
        Rules = Rules.ToList(),
        RememberedFiling = new Dictionary<string, string>(RememberedFiling),
        ExtraFolders = ArchiveFolders.Select(f => f.Path).Where(p => DemoData.Folders().All(d => d.Path != p)).ToList(),
        OofOn = OofOn,
        OofMessage = OofMessage,
        Signature = Signature,
        AutoFile = AutoFile,
        MicrosoftClientId = MicrosoftClientId,
        GoogleClientId = GoogleClientId,
        GoogleClientSecret = GoogleClientSecret,
        AiModel = AiModel,
        AutoAi = AutoAi,
        AiEngine = AiEngine,
        AiAutoChosen = true,
        LocalModel = LocalModel,
    });
}
