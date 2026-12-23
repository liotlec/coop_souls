using System.ComponentModel;
using System.Diagnostics;

namespace SeamlessLauncher.Core;

public interface IGameHost
{
    bool IsRunning(string processName);
    void Start(string exe, string workingDir);
    /// <summary>Lance un outil en ligne de commande sans montrer de console.</summary>
    void StartHidden(string exe, IEnumerable<string> args, string workingDir);
    void OpenUrl(string url);
}

public sealed class GameHost : IGameHost
{
    public bool IsRunning(string processName)
    {
        var found = Process.GetProcessesByName(processName);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    public void Start(string exe, string workingDir)
    {
        try { using var p = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = workingDir, UseShellExecute = true }); }
        catch (Win32Exception e) { throw new LauncherException("Windows n'a pas pu lancer le mod. Vérifie que ton antivirus ne l'a pas bloqué.", e); }
    }

    public void StartHidden(string exe, IEnumerable<string> args, string workingDir)
    {
        try { using var p = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = workingDir, UseShellExecute = false, CreateNoWindow = true }); }
        catch (Win32Exception e) { throw new LauncherException("Windows n'a pas pu lancer le chargeur de mods. Vérifie que ton antivirus ne l'a pas bloqué.", e); }
    }

    public void OpenUrl(string url)
    {
        try { using var p = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception e) { throw new LauncherException("Impossible d'ouvrir ton navigateur.", e); }
    }
}
