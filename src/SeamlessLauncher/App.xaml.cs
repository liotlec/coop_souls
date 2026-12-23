using System.Windows;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // « --bac-a-sable dossier » : essais sur de faux jeux, sans toucher aux vrais.
        var sandbox = e.Args is ["--bac-a-sable", var root] ? root : null;
        _single = new Mutex(true, sandbox is null ? "SeamlessLauncher" : "SeamlessLauncher.Essai", out var first);
        if (!first)
        {
            MessageBox.Show("Seamless Launcher est déjà ouvert.", "Seamless Launcher");
            Shutdown();
            return;
        }
        var paths = sandbox is null ? AppPaths.Real() : AppPaths.Sandbox(sandbox);
        new MainWindow(new MainViewModel(paths, new ModSource(), new GameHost())).Show();
    }
}
