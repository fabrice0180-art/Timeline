namespace Timeline;

/// <summary>Nom et version. Chaque année d'évolution, l'édition change (2028…) et la version continue.</summary>
public static class AppInfo
{
    public const string Edition = "2027";
    public const string Version = "1.13";
    public const string Publisher = "Fabrice M.";
    public static string Product => "Timeline " + Edition;
    public static string FullName => Product + " v" + Version;

    public static readonly (string Version, string Date, string[] Items)[] Changelog =
    {
        ("1.13", "19 décembre 2026", new[]
        {
            "Timeline choisit l'IA tout seul pour chaque mail : les mails sensibles restent sur l'ordinateur, les autres vont à Gemini, gratuit et rapide",
            "Un mail sensible n'est jamais envoyé en ligne sans votre accord (bouton « Préparer en ligne quand même »)",
            "Sous chaque réponse préparée : quelle IA l'a faite et pourquoi",
        }),
        ("1.12", "19 décembre 2026", new[]
        {
            "IA gratuite et rapide en ligne : Gemini (Google), réponse en quelques secondes",
            "Bouton « IA du PC (confidentiel) » sous chaque mail : pour les clients sensibles, le mail ne quitte pas l'ordinateur",
            "Si un modèle Gemini est retiré ou saturé, Timeline passe automatiquement au suivant",
        }),
        ("1.11", "18 décembre 2026", new[]
        {
            "IA gratuite intégrée : elle tourne sur votre ordinateur (Ollama), sans abonnement, sans limite, et vos mails ne sortent pas de chez vous",
            "Choix du modèle gratuit (Qwen 2.5, Mistral NeMo, Gemma 3, Llama 3.2) et téléchargement depuis Timeline, avec la progression",
            "Claude reste disponible en option payante",
        }),
        ("1.10", "18 décembre 2026", new[]
        {
            "Connexion en un clic avec Microsoft 365 / Outlook.com et Google : courrier, agenda et contacts synchronisés, sans mot de passe stocké",
            "Agenda réel à la semaine (précédente, suivante) et création de rendez-vous ; réunions Teams créées automatiquement avec Microsoft 365",
            "Contacts Microsoft et Google importés automatiquement",
            "Vraie IA (Claude) : lit le mail et ses documents joints (PDF, Word, texte), résume, repère les tâches et rédige la réponse à valider",
            "Tous les dossiers du serveur synchronisés, état lu / non lu et suivi partagés avec le serveur, classement et suppression appliqués sur le serveur",
            "Copie locale des mails : ouverture instantanée et recherche hors connexion",
            "Pièces jointes : ouvrir, enregistrer, joindre des fichiers (bouton ou glisser-déposer)",
            "Mise en forme des messages : gras, italique, souligné, surligné, couleurs, titres, listes, aperçu ; envoi en HTML",
            "Règles de classement personnalisées",
        }),
        ("0.9.0", "18 décembre 2026", new[]
        {
            "Premier vrai logiciel : 100 % natif en C#, sans navigateur, sur Windows et sur Mac",
            "Assistant « Ajouter un compte » : IMAP, POP et SMTP, serveurs trouvés automatiquement, test de connexion",
            "Connexions chiffrées imposées par défaut (SSL/TLS ou STARTTLS) et vérification du certificat du serveur",
            "Mots de passe rangés dans le coffre-fort du système (Windows) ou le Trousseau d'accès (Mac), jamais en clair",
            "Contacts, Tâches, Nouveau message, Classement et Réponses automatiques s'ouvrent dans leur propre fenêtre, par-dessus les mails",
            "Alertes de nouveaux mails en bas à droite de l'écran",
            "Classement automatique après lecture, avec choix proposés par l'IA en cas de doute et « Autre dossier »",
            "Thème vert",
            "Nouvelle icône sobre : agenda et courrier ; pastille rouge sur l'icône quand de nouveaux mails arrivent",
        }),
        ("0.8.2", "18 décembre 2026", new[] { "Maquette : thème vert par défaut" }),
        ("0.8.1", "18 décembre 2026", new[] { "Nouveau nom : Timeline 2027 (anciennement Alpine 2027)" }),
        ("0.8", "18 décembre 2026", new[] { "Maquette : fenêtres séparées, contacts et tâches" }),
    };
}
