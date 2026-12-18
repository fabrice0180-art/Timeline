using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    public const string Inbox = "Boîte de réception";
    public const string Sent = "Éléments envoyés";
    public const string Junk = "Courrier indésirable";
    public const string QueueKey = "@queue";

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
    public Dictionary<string, string> RememberedFiling { get; } = new();

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private Mail? _selectedMail;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "Prêt";
    [ObservableProperty] private bool _isMail = true;
    [ObservableProperty] private bool _autoFile = true;
    [ObservableProperty] private bool _doNotDisturb;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _oofOn;
    [ObservableProperty] private string _oofMessage = "Bonjour,\n\nJe suis absent et je lirai votre message à mon retour.\n\nCordialement,";
    [ObservableProperty] private string _signature = "Cordialement,\nFabrice M.";
    [ObservableProperty] private string _listTitle = Inbox;
    /// <summary>Des mails non lus attendent : l'icône du logiciel affiche sa pastille.</summary>
    [ObservableProperty] private bool _hasUnread;

    public bool IsCalendar => !IsMail;
    public bool HasMail => SelectedMail != null;
    public bool NoMail => SelectedMail == null;
    public bool NoAccount => Accounts.Count == 0;
    public string AutoFileLabel => AutoFile ? "Classement auto : activé" : "Classement auto : désactivé";
    public string OofBanner => "Réponses automatiques activées : " + OofMessage.Split('\n').FirstOrDefault(l => l.Trim().Length > 0);

    /// <summary>La vue ouvre la fenêtre « Où classer ce message ? ».</summary>
    public event Action<Mail, List<FilingChoice>>? FilingRequested;
    /// <summary>La vue affiche l'alerte en bas à droite de l'écran.</summary>
    public event Action<Mail>? NewMailArrived;
    /// <summary>La vue ouvre l'adresse (Teams, etc.) avec le navigateur ou l'application du système.</summary>
    public event Action<string>? OpenUrlRequested;

    [RelayCommand] private void OpenTeams() => OpenUrlRequested?.Invoke("https://teams.microsoft.com/");

    private readonly HashSet<string> _askedFiling = new();
    private readonly Queue<Mail> _demoIncoming = new();
    private readonly DispatcherTimer _timer;

    public MainViewModel()
    {
        var data = Storage.Load();
        foreach (var f in DemoData.Folders()) ArchiveFolders.Add(f);
        if (data != null)
        {
            foreach (var a in data.Accounts) Accounts.Add(a);
            foreach (var c in data.Contacts) Contacts.Add(c);
            foreach (var t in data.Tasks) Tasks.Add(t);
            foreach (var kv in data.RememberedFiling) RememberedFiling[kv.Key] = kv.Value;
            foreach (var p in data.ExtraFolders) if (ArchiveFolders.All(x => x.Path != p)) ArchiveFolders.Add(new Folder { Path = p });
            OofOn = data.OofOn;
            if (!string.IsNullOrWhiteSpace(data.OofMessage)) OofMessage = data.OofMessage;
            if (!string.IsNullOrWhiteSpace(data.Signature)) Signature = data.Signature;
            AutoFile = data.AutoFile;
        }
        if (data == null || data.Contacts.Count == 0) foreach (var c in DemoData.Contacts()) Contacts.Add(c);
        if (data == null || data.Tasks.Count == 0) foreach (var t in DemoData.Tasks()) Tasks.Add(t);
        foreach (var d in DemoData.Week()) Week.Add(d);

        if (Accounts.Count == 0)
        {
            AllMails.AddRange(DemoData.Mails());
            foreach (var m in DemoData.Incoming()) _demoIncoming.Enqueue(m);
            Status = "Démonstration : ajoutez votre compte (Fichier › Ajouter un compte) pour recevoir vos vrais mails";
        }

        BuildNav();
        SelectedNav = Nav.First();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => DeliverDemo();
        _timer.Start();

        if (Accounts.Count > 0) _ = SendReceiveAsync();
    }

    // ---------- Navigation ----------

    private void BuildNav()
    {
        var keep = SelectedNav?.Key;
        Nav.Clear();
        Nav.Add(new NavItem { Key = Inbox, Label = Inbox });
        Nav.Add(new NavItem { Key = QueueKey, Label = "À valider (IA)" });
        Nav.Add(new NavItem { Key = Sent, Label = Sent });
        Nav.Add(new NavItem { Key = Junk, Label = Junk });
        foreach (var f in ArchiveFolders.OrderBy(f => f.Path, StringComparer.CurrentCulture))
            Nav.Add(new NavItem { Key = f.Path, Label = f.Name, Indent = f.Indent });
        RefreshCounts();
        if (keep != null) SelectedNav = Nav.FirstOrDefault(n => n.Key == keep) ?? Nav.First();
    }

    private void RefreshCounts()
    {
        foreach (var n in Nav)
        {
            n.Count = n.Key == QueueKey
                ? AllMails.Count(m => m.AiPending)
                : AllMails.Count(m => m.Folder == n.Key && m.Unread);
        }
        HasUnread = AllMails.Any(m => m.Folder == Inbox && m.Unread);
    }

    partial void OnSelectedNavChanged(NavItem? value) => Refresh();
    partial void OnSearchChanged(string value) => Refresh();
    partial void OnAutoFileChanged(bool value) { OnPropertyChanged(nameof(AutoFileLabel)); Save(); }
    partial void OnIsMailChanged(bool value) => OnPropertyChanged(nameof(IsCalendar));
    partial void OnOofMessageChanged(string value) => OnPropertyChanged(nameof(OofBanner));

    public void Refresh()
    {
        var key = SelectedNav?.Key ?? Inbox;
        ListTitle = SelectedNav?.Label ?? Inbox;
        IEnumerable<Mail> q = key == QueueKey ? AllMails.Where(m => m.AiPending) : AllMails.Where(m => m.Folder == key);
        var words = Filer.Norm(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            q = AllMails.Where(m => words.All(w => Filer.Norm(m.From + " " + m.Subject + " " + m.Body + " " + m.Organization).Contains(w)));
            ListTitle = "Résultats pour « " + Search.Trim() + " »";
        }
        var current = SelectedMail;
        Mails.Clear();
        foreach (var m in q) Mails.Add(m);
        if (current != null && !Mails.Contains(current)) SelectedMail = null;
        RefreshCounts();
    }

    partial void OnSelectedMailChanged(Mail? oldValue, Mail? newValue)
    {
        OnPropertyChanged(nameof(HasMail));
        OnPropertyChanged(nameof(NoMail));
        if (newValue != null && newValue.Unread)
        {
            newValue.Unread = false;
            RefreshCounts();
        }
        // Une fois le mail lu et quitté, il part dans son dossier d'archivage.
        if (oldValue != null && AutoFile && oldValue.Folder == Inbox && !oldValue.Unread)
            Dispatcher.UIThread.Post(() => TryFile(oldValue, false));
    }

    // ---------- Classement ----------

    public void TryFile(Mail m, bool userAsked)
    {
        if (m.IsPhishing || m.IsSpam || m.AiPending) { if (userAsked) Status = "Ce message attend une action (sécurité ou validation IA) avant d'être classé"; return; }
        if (!userAsked && _askedFiling.Contains(m.Id)) return;
        var choices = Filer.Suggest(m, ArchiveFolders, RememberedFiling);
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
        if (ArchiveFolders.All(f => f.Path != folderPath) && folderPath.StartsWith("Archives/", StringComparison.Ordinal))
        {
            ArchiveFolders.Add(new Folder { Path = folderPath });
            BuildNav();
        }
        m.Folder = folderPath;
        if (remember && !string.IsNullOrEmpty(m.FromEmail)) RememberedFiling[m.FromEmail.ToLowerInvariant()] = folderPath;
        Refresh();
        Save();
    }

    [RelayCommand]
    private void FileSelected()
    {
        if (SelectedMail != null) TryFile(SelectedMail, true);
    }

    // ---------- IA : valider, corriger, rejeter ----------

    [RelayCommand]
    private void ValidateAi()
    {
        var m = SelectedMail;
        if (m?.AiDraft == null) return;
        m.AiStatus = "sent";
        AllMails.Add(new Mail
        {
            From = "Moi", FromEmail = "", Subject = "RE: " + m.Subject, Body = m.AiDraft, Time = DateTime.Now.ToString("HH:mm"),
            Account = m.Account, AccountBrush = m.AccountBrush, Folder = Sent, Unread = false,
        });
        Status = "Réponse validée par vous et envoyée à " + m.From;
        Refresh();
    }

    [RelayCommand]
    private void RejectAi()
    {
        if (SelectedMail?.AiDraft == null) return;
        SelectedMail.AiStatus = "rejected";
        Status = "Proposition rejetée : rien n'a été envoyé";
        Refresh();
    }

    // ---------- Sécurité ----------

    [RelayCommand]
    private void DeletePhishing()
    {
        if (SelectedMail == null) return;
        var m = SelectedMail;
        AllMails.Remove(m);
        SelectedMail = null;
        Status = "Message frauduleux supprimé et expéditeur bloqué";
        Refresh();
    }

    [RelayCommand]
    private void NotSpam()
    {
        if (SelectedMail == null) return;
        SelectedMail.IsSpam = false;
        SelectedMail.IsPhishing = false;
        SelectedMail.Folder = Inbox;
        Status = "Remis dans la boîte de réception ; l'expéditeur est approuvé";
        SelectedMail = null;
        Refresh();
    }

    [RelayCommand]
    private void ToggleFlag()
    {
        if (SelectedMail != null) SelectedMail.Flagged = !SelectedMail.Flagged;
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedMail == null) return;
        AllMails.Remove(SelectedMail);
        SelectedMail = null;
        Status = "Message supprimé";
        Refresh();
    }

    [RelayCommand] private void ShowMail() => IsMail = true;
    [RelayCommand] private void ShowCalendar() => IsMail = false;
    [RelayCommand] private void ToggleAutoFile() => AutoFile = !AutoFile;
    [RelayCommand] private void ToggleDnd() { DoNotDisturb = !DoNotDisturb; Status = DoNotDisturb ? "Ne pas déranger : alertes masquées" : "Alertes réactivées"; }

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
        Status = "Envoi/réception en cours…";
        var newOnes = new List<Mail>();
        var errors = new List<string>();
        foreach (var a in Accounts.ToList())
        {
            var pwd = SecretStore.Load(a.Id);
            if (pwd == null) { errors.Add(a.Name + " : mot de passe à ressaisir (Fichier › Comptes)"); continue; }
            try
            {
                var mails = await MailService.FetchAsync(a, pwd);
                foreach (var m in mails)
                {
                    if (AllMails.Any(x => x.Id == m.Id)) continue;
                    AllMails.Add(m);
                    if (m.Unread) newOnes.Add(m);
                }
            }
            catch (Exception ex)
            {
                errors.Add(a.Name + " : " + MailService.Explain(ex));
            }
        }
        Busy = false;
        Refresh();
        Status = errors.Count > 0 ? string.Join(" · ", errors) : "À jour · " + DateTime.Now.ToString("HH:mm");
        if (!DoNotDisturb) foreach (var m in newOnes.Take(3)) NewMailArrived?.Invoke(m);
    }

    // ---------- Comptes ----------

    public void AddAccount(MailAccount a, string password)
    {
        SecretStore.Save(a.Id, password);
        Accounts.Add(a);
        if (Accounts.Count == 1)
        {
            // On quitte la démonstration
            AllMails.RemoveAll(m => m.Account == "Démonstration");
            _demoIncoming.Clear();
        }
        OnPropertyChanged(nameof(NoAccount));
        Save();
        Refresh();
        _ = SendReceiveAsync();
    }

    public void RemoveAccount(MailAccount a)
    {
        SecretStore.Delete(a.Id);
        Accounts.Remove(a);
        AllMails.RemoveAll(m => m.Account == a.Name);
        OnPropertyChanged(nameof(NoAccount));
        Save();
        Refresh();
    }

    public async Task<string> SendAsync(MailAccount? account, string to, string cc, string subject, string body, bool important)
    {
        if (account == null)
        {
            AllMails.Add(new Mail { From = "Moi", Subject = subject, Body = body, Time = DateTime.Now.ToString("HH:mm"), Folder = Sent, Unread = false, Account = "Démonstration" });
            Refresh();
            return "Démonstration : message rangé dans Éléments envoyés (ajoutez un compte pour l'envoyer vraiment)";
        }
        var pwd = SecretStore.Load(account.Id) ?? throw new InvalidOperationException("mot de passe introuvable, ressaisissez-le dans Comptes");
        await MailService.SendAsync(account, pwd, to, cc, subject, body, important);
        AllMails.Add(new Mail { From = "Moi", Subject = subject, Body = body, Time = DateTime.Now.ToString("HH:mm"), Folder = Sent, Unread = false, Account = account.Name, AccountBrush = account.Brush });
        Refresh();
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
        RememberedFiling = new Dictionary<string, string>(RememberedFiling),
        ExtraFolders = ArchiveFolders.Select(f => f.Path).Where(p => DemoData.Folders().All(d => d.Path != p)).ToList(),
        OofOn = OofOn,
        OofMessage = OofMessage,
        Signature = Signature,
        AutoFile = AutoFile,
    });
}
