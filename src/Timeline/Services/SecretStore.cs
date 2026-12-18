using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Timeline.Services;

/// <summary>
/// Range les mots de passe hors du fichier de réglages :
/// Windows : chiffrés par Windows avec la session de l'utilisateur (DPAPI), illisibles sur un autre compte ou un autre PC ;
/// Mac : dans le Trousseau d'accès.
/// </summary>
public static class SecretStore
{
    private const string Service = "Timeline 2027";
    private static readonly Dictionary<string, string> Memory = new();

    private static string WinFile(string id) => Path.Combine(Storage.Folder, "secrets", id + ".bin");

    public static void Save(string accountId, string password)
    {
        Memory[accountId] = password;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(Path.GetDirectoryName(WinFile(accountId))!);
                var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(Service), DataProtectionScope.CurrentUser);
                File.WriteAllBytes(WinFile(accountId), data);
            }
            else if (OperatingSystem.IsMacOS())
            {
                Run("security", "add-generic-password", "-U", "-s", Service, "-a", accountId, "-w", password);
            }
        }
        catch
        {
            // Si le coffre-fort refuse, le mot de passe reste seulement en mémoire et sera redemandé au prochain lancement.
        }
    }

    public static string? Load(string accountId)
    {
        if (Memory.TryGetValue(accountId, out var p)) return p;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (!File.Exists(WinFile(accountId))) return null;
                var clear = ProtectedData.Unprotect(File.ReadAllBytes(WinFile(accountId)), Encoding.UTF8.GetBytes(Service), DataProtectionScope.CurrentUser);
                return Memory[accountId] = Encoding.UTF8.GetString(clear);
            }
            if (OperatingSystem.IsMacOS())
            {
                var (code, output) = Run("security", "find-generic-password", "-s", Service, "-a", accountId, "-w");
                if (code == 0) return Memory[accountId] = output.TrimEnd('\n', '\r');
            }
        }
        catch { }
        return null;
    }

    public static void Delete(string accountId)
    {
        Memory.Remove(accountId);
        try
        {
            if (OperatingSystem.IsWindows() && File.Exists(WinFile(accountId))) File.Delete(WinFile(accountId));
            else if (OperatingSystem.IsMacOS()) Run("security", "delete-generic-password", "-s", Service, "-a", accountId);
        }
        catch { }
    }

    public static string Where => OperatingSystem.IsMacOS()
        ? "le Trousseau d'accès du Mac"
        : OperatingSystem.IsWindows() ? "le coffre chiffré de Windows, lié à votre session" : "la mémoire (redemandé à chaque lancement)";

    private static (int, string) Run(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi)!;
        var output = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(5000);
        return (proc.ExitCode, output);
    }
}
