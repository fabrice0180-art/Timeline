using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Timeline.Models;
using Timeline.Services;
using Timeline.ViewModels;

namespace Timeline.Views;

/// <summary>Réglages : réponses automatiques, signature, connexions Microsoft et Google, intelligence artificielle, règles de classement.</summary>
public class SettingsWindow : Window
{
    private readonly TabControl _tabs;
    private readonly MainViewModel _vm;
    private readonly Action<string> _openUrl;
    private readonly StackPanel _rulesList = new() { Spacing = 6 };

    public SettingsWindow(MainViewModel vm, int tab, Action<string> openUrl)
    {
        _vm = vm;
        _openUrl = openUrl;
        Ui.Base(this, "Réglages", 760, 640);
        DataContext = vm;

        _tabs = new TabControl
        {
            Items =
            {
                Tab("Réponses automatiques", OofTab()),
                Tab("Signature", SignatureTab()),
                Tab("Connexions", ConnectionsTab()),
                Tab("Intelligence artificielle", AiTab()),
                Tab("Règles", RulesTab()),
            },
        };
        SelectTab(tab);

        Content = new DockPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new StackPanel
                {
                    [DockPanel.DockProperty] = Dock.Bottom, Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 12, 0, 0),
                    Children = { Ui.Btn("Enregistrer et fermer", "primary", (_, _) => { SaveAll(); Close(); }) },
                },
                _tabs,
            },
        };
        Closed += (_, _) => SaveAll();
    }

    public void SelectTab(int i) => _tabs.SelectedIndex = Math.Clamp(i, 0, 4);

    private void SaveAll()
    {
        _vm.ApplyOAuthSettings();
        _vm.Save();
    }

    private static TabItem Tab(string header, Control content) => new()
    {
        Header = header, FontSize = 14,
        Content = new ScrollViewer { Content = new StackPanel { Spacing = 10, Margin = new Thickness(4, 14, 4, 4), Children = { content } } },
    };

    private static TextBox Bound(string path, bool multiline = false, string watermark = "")
    {
        var tb = new TextBox { Watermark = watermark };
        if (multiline) { tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap; tb.MinHeight = 180; }
        tb.Bind(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        return tb;
    }

    private static CheckBox BoundCheck(string path, string text)
    {
        var cb = new CheckBox { Content = text };
        cb.Bind(CheckBox.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        return cb;
    }

    private static TextBlock Note(string text) => Ui.Text(text, 12, false, "#5A6B80");

    private Control Link(string text, string url)
    {
        var b = Ui.Btn(text, "ghost", (_, _) => _openUrl(url));
        b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }

    // ---------- Onglets ----------

    private Control OofTab() => new StackPanel
    {
        Spacing = 10,
        Children =
        {
            BoundCheck(nameof(MainViewModel.OofOn), "Je suis absent : afficher le rappel"),
            Bound(nameof(MainViewModel.OofMessage), true),
            Note("Un bandeau vous rappelle que l'absence est active. L'envoi automatique par le serveur, même ordinateur éteint, arrive dans une prochaine version."),
        },
    };

    private Control SignatureTab() => new StackPanel
    {
        Spacing = 10,
        Children =
        {
            Note("Insérée avec « Insérer la signature » et ajoutée aux réponses préparées par l'IA. Mise en forme possible : **gras**, *italique*, [vert]couleur[/vert]."),
            Bound(nameof(MainViewModel.Signature), true),
        },
    };

    private Control ConnectionsTab() => new StackPanel
    {
        Spacing = 10,
        Children =
        {
            Ui.Text("Connexion Microsoft 365 / Outlook.com et Google", 18, true),
            Note("Pour se connecter « par la page Microsoft » ou « par la page Google », Timeline doit être déclaré une fois chez chacun. " +
                 "C'est gratuit et prend 10 minutes ; ensuite, chaque compte se connecte en un clic, sans mot de passe stocké."),

            Ui.Text("Microsoft (Outlook.com, Hotmail, Microsoft 365)", 15, true, "#0F6CBD"),
            Note("1. Ouvrez le portail Microsoft Entra › Inscriptions d'applications › Nouvelle inscription.\n" +
                 "2. Nom : Timeline. Types de comptes : « Comptes dans un annuaire organisationnel et comptes Microsoft personnels ».\n" +
                 "3. URI de redirection : plateforme « Client public / natif (mobile et bureau) », adresse http://localhost\n" +
                 "4. Copiez l'« ID d'application (client) » ci-dessous.\n" +
                 "5. Dans « Authentification », activez « Autoriser les flux clients publics »."),
            Link("Ouvrir le portail Microsoft Entra", "https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade"),
            Bound(nameof(MainViewModel.MicrosoftClientId), false, "ID d'application (client) Microsoft"),

            Ui.Text("Google (Gmail, Google Agenda, contacts)", 15, true, "#D93025"),
            Note("1. Google Cloud Console › nouveau projet « Timeline ».\n" +
                 "2. Activez les API : Gmail API, Google Calendar API, People API.\n" +
                 "3. Écran de consentement OAuth : type « Externe », ajoutez votre adresse comme utilisateur test.\n" +
                 "4. Identifiants › Créer › ID client OAuth › type « Application de bureau ».\n" +
                 "5. Copiez l'ID client et le code secret ci-dessous.\n" +
                 "Tant que l'application reste « en test », Google redemande la connexion tous les 7 jours. " +
                 "Pour Gmail seul, le mot de passe d'application en IMAP reste la solution la plus simple."),
            Link("Ouvrir Google Cloud Console", "https://console.cloud.google.com/apis/credentials"),
            Bound(nameof(MainViewModel.GoogleClientId), false, "ID client Google"),
            Bound(nameof(MainViewModel.GoogleClientSecret), false, "Code secret du client Google"),
        },
    };

    private Control AiTab()
    {
        var key = new TextBox { PasswordChar = '•', Watermark = AiService.HasKey ? "Clé enregistrée (laisser vide pour la garder)" : "Collez votre clé d'API Claude (sk-ant-…)" };
        var state = Note(AiService.HasKey ? "Clé enregistrée dans " + SecretStore.Where + "." : "Aucune clé enregistrée : l'IA est désactivée.");
        var saveKey = Ui.Btn("Enregistrer la clé", "primary", (_, _) =>
        {
            var k = (key.Text ?? "").Trim();
            if (k.Length == 0) return;
            SecretStore.Save(AiService.KeyName, k);
            key.Text = "";
            state.Text = "Clé enregistrée dans " + SecretStore.Where + ".";
        });
        var removeKey = Ui.Btn("Supprimer la clé", "ghost", (_, _) =>
        {
            SecretStore.Delete(AiService.KeyName);
            state.Text = "Clé supprimée : l'IA est désactivée.";
        });
        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text("Intelligence artificielle", 18, true),
                Note("L'IA (Claude, d'Anthropic) lit le mail et ses documents joints (PDF, Word, texte), indique de quoi il s'agit, résume, " +
                     "repère les tâches et rédige la réponse. Rien n'est envoyé sans votre validation."),
                Note("Confidentialité : le texte du mail et des documents est envoyé à Anthropic pour être traité, avec votre propre clé. " +
                     "N'activez pas l'IA pour des messages que vous ne devez pas confier à un prestataire."),
                Link("Créer une clé d'API (Claude Console)", "https://console.anthropic.com/settings/keys"),
                key,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { saveKey, removeKey } },
                state,
                Ui.Text("Modèle", 13, true),
                Bound(nameof(MainViewModel.AiModel), false, "claude-sonnet-5-5"),
                BoundCheck(nameof(MainViewModel.AutoAi), "Préparer automatiquement la réponse des nouveaux mails (5 au plus par relève)"),
                Note("Chaque analyse est facturée par Anthropic sur votre compte (quelques centimes par mail, davantage avec de longs documents)."),
            },
        };
    }

    private Control RulesTab()
    {
        var field = new ComboBox { ItemsSource = new[] { "Expéditeur", "Objet" }, SelectedIndex = 0, Width = 140 };
        var contains = new TextBox { Watermark = "contient… (ex. : orion-industrie.fr)" };
        var folder = new ComboBox
        {
            ItemsSource = _vm.ArchiveFolders.Select(f => f.Path).OrderBy(p => p).ToList(),
            PlaceholderText = "Dossier d'archivage",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var add = Ui.Btn("Ajouter la règle", "primary", (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(contains.Text) || folder.SelectedItem is not string path) return;
            _vm.Rules.Add(new FilingRule { Field = field.SelectedItem as string ?? "Expéditeur", Contains = contains.Text.Trim(), Folder = path });
            contains.Text = "";
            _vm.Save();
            FillRules();
        });
        FillRules();
        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text("Règles de classement", 18, true),
                Note("Appliquées en premier quand un mail lu est rangé. Les choix mémorisés dans « Où classer ce message ? » apparaissent aussi ici."),
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,*,Auto"),
                    Children =
                    {
                        field,
                        new ContentControl { [Grid.ColumnProperty] = 1, Margin = new Thickness(8, 0), Content = contains },
                        new ContentControl { [Grid.ColumnProperty] = 2, Margin = new Thickness(0, 0, 8, 0), Content = folder },
                        new ContentControl { [Grid.ColumnProperty] = 3, Content = add },
                    },
                },
                _rulesList,
            },
        };
    }

    private void FillRules()
    {
        _rulesList.Children.Clear();
        foreach (var r in _vm.Rules.ToList())
            _rulesList.Children.Add(Row(r.Label, () => { _vm.Rules.Remove(r); _vm.Save(); FillRules(); }));
        foreach (var kv in _vm.RememberedFiling.ToList())
            _rulesList.Children.Add(Row("Mémorisé : mails de " + kv.Key + " → " + kv.Value, () => { _vm.RememberedFiling.Remove(kv.Key); _vm.Save(); FillRules(); }));
        if (_rulesList.Children.Count == 0) _rulesList.Children.Add(Note("Aucune règle pour l'instant."));
    }

    private static Control Row(string text, Action remove)
    {
        var del = Ui.Btn("Supprimer", "ghost", (_, _) => remove());
        return new Border
        {
            Classes = { "card" }, Padding = new Thickness(12, 6),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center },
                    new ContentControl { [Grid.ColumnProperty] = 1, Content = del, Margin = new Thickness(8, 0, 0, 0) },
                },
            },
        };
    }
}
