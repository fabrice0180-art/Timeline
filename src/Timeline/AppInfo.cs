namespace Timeline;

/// <summary>Nom et version. Chaque année d'évolution, l'édition change (2028…) et la version continue.</summary>
public static class AppInfo
{
    public const string Edition = "2027";
    public const string Version = "0.9.0";
    public const string Publisher = "Fabrice M.";
    public static string Product => "Timeline " + Edition;
    public static string FullName => Product + " v" + Version;

    public static readonly (string Version, string Date, string[] Items)[] Changelog =
    {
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
