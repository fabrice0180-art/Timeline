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

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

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
