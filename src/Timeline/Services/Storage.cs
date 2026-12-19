using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Timeline.Models;

namespace Timeline.Services;

/// <summary>Réglages, comptes, contacts et tâches enregistrés sur l'ordinateur (jamais les mots de passe).</summary>
public static class Storage
{
    public static string Folder
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(root, "Timeline");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public class Data
    {
        public List<MailAccount> Accounts { get; set; } = new();
        public List<Contact> Contacts { get; set; } = new();
        public List<TaskItem> Tasks { get; set; } = new();
        public Dictionary<string, string> RememberedFiling { get; set; } = new();
        public List<string> ExtraFolders { get; set; } = new();
        public bool OofOn { get; set; }
        public string OofMessage { get; set; } = "";
        public string Signature { get; set; } = "";
        public bool AutoFile { get; set; } = true;
        public List<FilingRule> Rules { get; set; } = new();
        // Connexions Microsoft et Google (identifiants d'application, pas des secrets personnels)
        public string MicrosoftClientId { get; set; } = "";
        public string GoogleClientId { get; set; } = "";
        public string GoogleClientSecret { get; set; } = "";
        // Intelligence artificielle
        public string AiModel { get; set; } = "claude-sonnet-5-5";
        public bool AutoAi { get; set; }
        public string AiEngine { get; set; } = "auto";
        public bool AiAutoChosen { get; set; }
        public string LocalModel { get; set; } = "qwen2.5:7b";
    }

    private static string MailsPath => Path.Combine(Folder, "courrier.json");

    /// <summary>Copie locale des mails : ouverture instantanée, recherche et lecture hors connexion.</summary>
    public static List<Mail> LoadMails()
    {
        try
        {
            if (!File.Exists(MailsPath)) return new();
            return JsonSerializer.Deserialize<List<Mail>>(File.ReadAllText(MailsPath), Options) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public static void SaveMails(IEnumerable<Mail> mails)
    {
        try
        {
            var tmp = MailsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(mails, Options));
            File.Move(tmp, MailsPath, true);
        }
        catch { }
    }

    public static string AttachmentFolder(string mailId)
    {
        var safe = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(mailId)))[..16];
        var dir = Path.Combine(Folder, "pieces-jointes", safe);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string FilePath => Path.Combine(Folder, "timeline.json");

    public static Data? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            return JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath), Options);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(Data data)
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, Options));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }
}
