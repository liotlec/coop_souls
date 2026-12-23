using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SeamlessLauncher.Core;

public sealed class AppPaths
{
    public string? SteamRoot { get; init; }
    public required string Downloads { get; init; }
    public required string Data { get; init; }
    /// <summary>En mode bac à sable, remplace les dossiers de sauvegardes de Windows.</summary>
    public string? SavesOverride { get; init; }

    public string SaveDir(GameDef g) =>
        Path.Combine(SavesOverride ?? Environment.GetFolderPath(g.SaveRoot), g.SavePath);

    public static AppPaths Real() => new()
    {
        SteamRoot = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
        Downloads = KnownDownloads(),
        Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeamlessLauncher"),
    };

    /// <summary>Tout se passe sous <paramref name="root"/> : sert aux essais, sans toucher aux vrais jeux.</summary>
    public static AppPaths Sandbox(string root)
    {
        root = Path.GetFullPath(root);
        return new()
        {
            SteamRoot = Path.Combine(root, "Steam"),
            Downloads = Path.Combine(root, "Downloads"),
            Data = Path.Combine(root, "Data"),
            SavesOverride = Path.Combine(root, "Saves"),
        };
    }

    private static string KnownDownloads()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0)
        {
            try { return Marshal.PtrToStringUni(p)!; }
            finally { Marshal.FreeCoTaskMem(p); }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
}
