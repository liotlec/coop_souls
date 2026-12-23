namespace SeamlessLauncher.Core;

/// <summary>Attend qu'un zip du mod arrive dans Téléchargements. Le contenu fait foi, pas le nom du fichier.</summary>
public static class DownloadWatcher
{
    // Windows date les fichiers avec une horloge un peu en retard sur DateTime.UtcNow.
    private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(2);

    public static Task<string> WaitAsync(string folder, GameDef game, DateTime sinceUtc, TimeSpan every, CancellationToken ct) =>
        WaitAsync(folder, zip => ModInstaller.IsModArchive(zip, game), sinceUtc, every, ct);

    public static async Task<string> WaitAsync(string folder, Func<string, bool> match, DateTime sinceUtc, TimeSpan every, CancellationToken ct)
    {
        sinceUtc -= ClockMargin;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (await Task.Run(() => Find(folder, match, sinceUtc), ct) is { } zip) return zip;
            await Task.Delay(every, ct);
        }
    }

    /// <summary>
    /// Attend l'un des mods demandés, reconnu à son empreinte. <paramref name="other"/> est appelé
    /// quand un nouveau fichier porte le bon numéro Nexus sans être la bonne version.
    /// </summary>
    public static async Task<(ModRef Mod, string File)> WaitModAsync(string folder, IReadOnlyList<ModRef> wanted, DateTime sinceUtc,
        TimeSpan every, Action<ModRef, string> other, CancellationToken ct)
    {
        sinceUtc -= ClockMargin;
        var seen = new HashSet<(string, long, DateTime)>();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var f in Archives(folder))
            {
                var sameName = wanted.Any(m => m.FileName.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
                var isNew = f.LastWriteTimeUtc >= sinceUtc || f.CreationTimeUtc >= sinceUtc;
                if (f.Length == 0 || !(isNew || sameName) || seen.Contains((f.FullName, f.Length, f.LastWriteTimeUtc))) continue;
                string hash;
                try { hash = await Task.Run(() => ModLibrary.Hash(f.FullName), ct); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; } // encore en téléchargement
                seen.Add((f.FullName, f.Length, f.LastWriteTimeUtc));
                if (wanted.FirstOrDefault(m => m.Hash == hash) is { } found) return (found, f.FullName);
                var (_, id) = NexusLinks.FromFileName(f.Name);
                if (id > 0 && wanted.FirstOrDefault(m => m.NexusId == id) is { } near) other(near, f.Name);
            }
            await Task.Delay(every, ct);
        }
    }

    private static List<FileInfo> Archives(string folder)
    {
        try
        {
            return !Directory.Exists(folder) ? [] : new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => ModLibrary.Extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static string? Find(string folder, GameDef game, DateTime sinceUtc) =>
        Find(folder, zip => ModInstaller.IsModArchive(zip, game), sinceUtc);

    private static string? Find(string folder, Func<string, bool> match, DateTime sinceUtc)
    {
        if (!Directory.Exists(folder)) return null;
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*.zip")
                .Where(f => f.LastWriteTimeUtc >= sinceUtc || f.CreationTimeUtc >= sinceUtc)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault(f => match(f.FullName))?.FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
