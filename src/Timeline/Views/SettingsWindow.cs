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
        // --- Choix du moteur ---
        var autoRadio = new RadioButton { GroupName = "moteur", Content = "Automatique (recommandé) : Timeline choisit l'IA pour chaque mail", IsChecked = _vm.AiEngine == "auto" };
        autoRadio.IsCheckedChanged += (_, _) => { if (autoRadio.IsChecked == true) { _vm.AiEngine = "auto"; _vm.Save(); } };
        var geminiRadio = new RadioButton { GroupName = "moteur", Content = "Toujours Gemini (gratuit, en ligne, rapide)", IsChecked = _vm.AiEngine == "gemini" };
        var localRadio = new RadioButton { GroupName = "moteur", Content = "Toujours l'IA de l'ordinateur (gratuite, plus lente, rien ne sort)", IsChecked = _vm.AiEngine == "local" };
        var claudeRadio = new RadioButton { GroupName = "moteur", Content = "Toujours Claude (payant, en ligne)", IsChecked = _vm.AiEngine == "claude" };
        geminiRadio.IsCheckedChanged += (_, _) => { if (geminiRadio.IsChecked == true) { _vm.AiEngine = "gemini"; _vm.Save(); } };
        localRadio.IsCheckedChanged += (_, _) => { if (localRadio.IsChecked == true) { _vm.AiEngine = "local"; _vm.Save(); } };
        claudeRadio.IsCheckedChanged += (_, _) => { if (claudeRadio.IsChecked == true) { _vm.AiEngine = "claude"; _vm.Save(); } };

        // --- IA gratuite (Ollama) ---
        var status = Ui.Text("Vérification…", 13, true, "#2B3A4E");
        var models = new ComboBox
        {
            ItemsSource = AiService.LocalModels.Select(m => m.Label).ToList(),
            SelectedIndex = Math.Max(0, Array.FindIndex(AiService.LocalModels, m => m.Name == _vm.LocalModel)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 8, IsVisible = false };
        var barText = Note("");
        Button? download = null;

        async void Check()
        {
            var (running, installed) = await AiService.LocalStatusAsync();
            var model = AiService.LocalModels[Math.Max(0, models.SelectedIndex)].Name;
            if (!running)
            {
                status.Text = "✖ Ollama n'est pas démarré. Installez-le (gratuit), puis cliquez sur « Vérifier ».";
                status.Foreground = new SolidColorBrush(Color.Parse("#8E1418"));
                if (download != null) download.IsEnabled = false;
            }
            else if (!AiService.HasModel(installed, model))
            {
                status.Text = "● Ollama est prêt. Il reste à télécharger le modèle choisi (une seule fois).";
                status.Foreground = new SolidColorBrush(Color.Parse("#8A5A00"));
                if (download != null) download.IsEnabled = true;
            }
            else
            {
                status.Text = "✔ IA gratuite prête : " + model + ". Rien n'est envoyé sur Internet.";
                status.Foreground = new SolidColorBrush(Color.Parse("#0A5C63"));
                if (download != null) download.IsEnabled = false;
            }
        }

        models.SelectionChanged += (_, _) =>
        {
            if (models.SelectedIndex < 0) return;
            _vm.LocalModel = AiService.LocalModels[models.SelectedIndex].Name;
            _vm.Save();
            Check();
        };

        download = Ui.Btn("Télécharger le modèle", "primary", async (_, _) =>
        {
            var model = AiService.LocalModels[Math.Max(0, models.SelectedIndex)].Name;
            download!.IsEnabled = false;
            bar.IsVisible = true;
            var progress = new Progress<(double Ratio, string Text)>(p =>
            {
                bar.Value = p.Ratio;
                barText.Text = p.Ratio > 0 ? p.Text + " — " + (int)(p.Ratio * 100) + " %" : p.Text;
            });
            try
            {
                await AiService.PullAsync(model, progress);
                barText.Text = "Modèle installé.";
            }
            catch (Exception ex)
            {
                barText.Text = "Téléchargement impossible : " + ex.Message;
            }
            bar.IsVisible = false;
            Check();
        });
        download.IsEnabled = false;
        var verify = Ui.Btn("Vérifier", "ghost", (_, _) => Check());
        Check();

        // --- Gemini (gratuit, en ligne) ---
        var gKey = new TextBox { PasswordChar = '•', Watermark = AiService.HasGeminiKey ? "Clé enregistrée (laisser vide pour la garder)" : "Collez votre clé Gemini (gratuite)" };
        var gState = Note(AiService.HasGeminiKey ? "✔ Clé Gemini enregistrée dans " + SecretStore.Where + "." : "Aucune clé Gemini enregistrée.");
        var gSave = Ui.Btn("Enregistrer la clé", "primary", (_, _) =>
        {
            var k = (gKey.Text ?? "").Trim();
            if (k.Length == 0) return;
            SecretStore.Save(AiService.GeminiKeyName, k);
            gKey.Text = "";
            gState.Text = "✔ Clé Gemini enregistrée dans " + SecretStore.Where + ".";
            if (_vm.AiEngine != "auto") geminiRadio.IsChecked = true;
        });
        var gRemove = Ui.Btn("Supprimer", "ghost", (_, _) =>
        {
            SecretStore.Delete(AiService.GeminiKeyName);
            gState.Text = "Clé Gemini supprimée.";
        });

        // --- Claude (option payante) ---
        var key = new TextBox { PasswordChar = '•', Watermark = AiService.HasKey ? "Clé enregistrée (laisser vide pour la garder)" : "Collez votre clé d'API Claude (sk-ant-…)" };
        var keyState = Note(AiService.HasKey ? "Clé enregistrée dans " + SecretStore.Where + "." : "Aucune clé enregistrée.");
        var saveKey = Ui.Btn("Enregistrer la clé", "ghost", (_, _) =>
        {
            var k = (key.Text ?? "").Trim();
            if (k.Length == 0) return;
            SecretStore.Save(AiService.KeyName, k);
            key.Text = "";
            keyState.Text = "Clé enregistrée dans " + SecretStore.Where + ".";
        });
        var removeKey = Ui.Btn("Supprimer la clé", "ghost", (_, _) =>
        {
            SecretStore.Delete(AiService.KeyName);
            keyState.Text = "Clé supprimée.";
        });

        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text("Intelligence artificielle", 18, true),
                Note("L'IA lit le mail et ses documents joints (PDF, Word, texte), indique de quoi il s'agit, résume, repère les tâches " +
                     "et rédige la réponse. Rien n'est envoyé sans votre validation."),
                autoRadio,
                Note("En automatique : un mail sensible (pièce jointe, contrat, audit, devis, facture, mail d'un client…) reste sur votre ordinateur ; " +
                     "les autres vont à Gemini, gratuit et rapide. Si une IA n'est pas prête, Timeline prend l'autre, mais n'envoie jamais un mail sensible en ligne sans votre accord. " +
                     "Sous chaque réponse, Timeline indique quelle IA l'a préparée et pourquoi."),
                geminiRadio,
                localRadio,
                claudeRadio,
                BoundCheck(nameof(MainViewModel.AutoAi), "Préparer automatiquement la réponse des nouveaux mails (5 au plus par relève)"),

                new Border
                {
                    Classes = { "card" },
                    Child = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            Ui.Text("Gemini, gratuit et rapide (Google)", 15, true, "#0F6CBD"),
                            Note("Réponse en quelques secondes, avec un nombre de demandes gratuites par jour largement suffisant pour une boîte mail. " +
                                 "Pour l'obtenir : connectez-vous à Google AI Studio avec votre compte Google, cliquez sur « Create API key », copiez la clé ici."),
                            Note("⚠ Confidentialité : sur l'offre gratuite, Google peut utiliser le contenu envoyé pour améliorer ses produits, et des personnes peuvent le lire. " +
                                 "Pour un mail client confidentiel, utilisez le bouton « IA du PC (confidentiel) » sous le message : il reste sur votre ordinateur."),
                            Link("Obtenir ma clé gratuite (Google AI Studio)", "https://aistudio.google.com/apikey"),
                            gKey,
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { gSave, gRemove } },
                            gState,
                        },
                    },
                },

                new Border
                {
                    Classes = { "card" },
                    Child = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            Ui.Text("IA gratuite sur votre ordinateur (confidentielle)", 15, true, "#0A5C63"),
                            Note("Fonctionne avec Ollama, un logiciel gratuit qui fait tourner l'IA sur votre PC ou votre Mac. " +
                                 "Gratuit et illimité, et vos mails ne quittent jamais l'ordinateur. Une réponse prend de 20 secondes à 1 minute selon le modèle."),
                            Note("Étape 1 : installez Ollama (une fois).  Étape 2 : choisissez un modèle et téléchargez-le (une fois).  C'est tout."),
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Link("Installer Ollama (gratuit)", "https://ollama.com/download"), verify } },
                            status,
                            Ui.Text("Modèle", 13, true),
                            models,
                            download,
                            bar,
                            barText,
                        },
                    },
                },

                new Border
                {
                    Classes = { "card" },
                    Child = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            Ui.Text("Claude en ligne (option payante)", 15, true, "#5A6B80"),
                            Note("Plus rapide et meilleur sur les longs documents. Facturé par Anthropic sur votre compte (quelques centimes par mail). " +
                                 "Le texte des mails analysés est envoyé à Anthropic."),
                            Link("Créer une clé d'API (Claude Console)", "https://console.anthropic.com/settings/keys"),
                            key,
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { saveKey, removeKey } },
                            keyState,
                            Bound(nameof(MainViewModel.AiModel), false, "claude-sonnet-5-5"),
                        },
                    },
                },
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
