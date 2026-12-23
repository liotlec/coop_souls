using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Threading;

namespace SeamlessLauncher.Tests;

/// <summary>Charge la vraie fenêtre. Avec SEAMLESS_CAPTURES=dossier, enregistre aussi une image de chaque état.</summary>
public sealed class ScreenTests
{
    [Fact] public void Tous_les_ecrans_s_affichent()
    {
        Exception? error = null;
        var thread = new Thread(() => { try { Run(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    private static void Run()
    {
        using var box = new Sandbox();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/SeamlessLauncher;component/Theme.xaml", UriKind.Relative) };
        var nexus = new FakeNexus();
        var vm = new MainViewModel(box.Paths, new FakeSource(box) { Version = "0.11" }, new FakeHost(), nexus);
        foreach (var g in vm.Games) g.Latest = new("0.11");
        var installer = new ModInstaller(box.Paths);
        installer.Install(Games.DarkSouls3, box.Dir(Games.DarkSouls3), box.Zip(Games.DarkSouls3), "x", false);
        var state = vm.Settings.Game("ds3");
        (state.Version, state.Fingerprint) = ("0.10", ModInstaller.Fingerprint(Games.DarkSouls3, box.Dir(Games.DarkSouls3)));
        foreach (var g in vm.Games) g.Refresh();

        var window = new MainWindow(vm);
        var content = (FrameworkElement)window.Content;
        content.DataContext = vm;
        Shot("er", 1264, 800);
        vm.Game = vm.Games[3];
        Shot("ds2", 1264, 800);
        vm.Game = vm.Games[4];
        Shot("ac6", 1264, 800);
        Shot("ac6-petit", 1064, 660);
        vm.Game = vm.Games[1];
        Shot("ds3-maj", 1264, 800);
        Assert.True(((UIElement)window.FindName("PlayAnywayButton")).IsEnabled);
        Shot("ds3-petit", 1064, 660);
        // Un modpack avec deux mods présents et un à télécharger.
        vm.Mods.NewPack.Execute(null);
        foreach (var file in new[]
        {
            box.Mod("Armures plus belles-1412-1-2-1700000000.zip", "parts/am_m_1000.partsbnd.dcx"),
            box.Mod("Mod trouve sur un forum avec un nom vraiment long.zip", "parts/am_m_1000.partsbnd.dcx", "aide.dll"),
        })
        {
            var root = "";
            var (name, id) = NexusLinks.FromFileName(file);
            var mod = new ModRef(ModLibrary.Hash(file), name, Path.GetFileName(file), id, root);
            vm.Mods.Library.Install(Games.DarkSouls3, mod, file);
            vm.Mods.Pack!.Mods.Add(mod);
        }
        vm.Mods.Pack!.Mods.Add(new ModRef(new string('a', 32), "Interface en français", "Interface en francais-77-2-0-1700000001.zip", 77, ""));
        vm.Mods.Reload();
        vm.ShowMods = true;
        vm.Mods.CopyCode.Execute(null);
        Shot("mods-ds3", 1264, 800);
        Shot("mods-ds3-petit", 1064, 660);
        Shot("mods-ds3-entier", 1264, 1150);
        vm.ShowSession = true;
        vm.Games[1].Set(Phase.Ready);
        Shot("ds3-pret-modpack", 1264, 800);
        vm.Game = vm.Games[0];
        vm.Games[0].Set(Phase.Ready);
        Shot("er-pret", 1264, 800);
        Shot("er-grand", 1920, 1000);
        Shot("er-petit", 1064, 660);
        vm.Game = vm.Games[2];
        vm.Games[2].Set(Phase.Ready);
        Shot("dsr-pret", 1264, 800);
        vm.Game = vm.Games[0];
        vm.ShowMods = true;
        Shot("mods-er-vide", 1264, 800);
        // Le catalogue : vide, rempli, puis en attente du fichier.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        vm.ShowCatalog = true;
        Shot("catalogue-er-vide", 1264, 800);
        nexus.Answer = (_, _) => Task.FromResult(new CatalogPage(23, 3, [FakeNexus.Mod(1) with { Name = "Un mod dont le nom est vraiment beaucoup trop long pour tenir sur une ligne", Summary = string.Concat(Enumerable.Repeat("Un résumé très long. ", 12)), Author = "Ifrit - actiontheory - a little bit of me" }, FakeNexus.Mod(2), FakeNexus.Mod(3)]));
        vm.Catalog.Search.Execute(null);
        Shot("catalogue-er", 1264, 800);
        vm.Catalog.Rows[0].Add.Execute(null);
        Shot("catalogue-er-attente", 1064, 660);
        Assert.True(((UIElement)window.FindName("CancelCatalogButton")).IsEnabled);
        vm.Mods.Cancel.Execute(null);
        for (var i = 0; i < 100 && vm.Mods.IsWaiting; i++) { Thread.Sleep(10); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); }
        Assert.False(vm.Mods.IsWaiting);
        vm.Game = vm.Games[2];
        Shot("catalogue-dsr", 1264, 800);
        vm.ShowMods = true;
        Shot("mods-dsr", 1264, 800);
        vm.ShowRandomizer = true;
        Shot("rando-dsr", 1264, 800);
        vm.Game = vm.Games[1];
        Shot("rando-ds3-vide", 1264, 800);
        new Randomizer(box.Paths).Install(Games.DarkSouls3, box.Dir(Games.DarkSouls3), RandomizerTests.Zip(box, Games.DarkSouls3, "ds3.zip"));
        vm.Settings.Game("ds3").Randomizer.Archive = new ModRef(new string('b', 32), "Randomizer", "ds3.zip", 361, "");
        vm.Settings.Game("ds3").Randomizer.Enabled = true;
        RandomizerTests.Mix(box, Games.DarkSouls3);
        vm.Randomizer.OnGameSwitched();
        vm.PollGames();
        vm.Randomizer.CopyCode.Execute(null);
        vm.Games[1].Set(Phase.Ready);
        Shot("rando-ds3", 1264, 800);
        Shot("rando-ds3-petit", 1064, 660);
        vm.Game = vm.Games[2];
        vm.ShowSession = true;
        vm.Games[2].Set(Phase.Waiting);
        Shot("dsr-attente", 1264, 800);
        Shot("dsr-attente-petit", 1064, 660);
        for (var i = 0; i < 5; i++) vm.AddGroup.Execute(null);
        vm.Group.Password = "é";
        vm.Games[2].Refresh("Le jeu n'a pas démarré. Vérifie que Steam est ouvert et que ton antivirus ne bloque pas le mod.");
        Shot("dsr-erreur-groupes", 1064, 660);
        var variant = new VariantWindow("Armures.zip", ["Version légère", "Version complète"]);
        Palette.Apply(variant.Resources, Games.DarkSouls3);
        content = (FrameworkElement)variant.Content;
        Shot("variante", 496, 300);
        app.Shutdown();

        void Shot(string name, int w, int h)
        {
            content.Measure(new Size(w, h));
            content.Arrange(new Rect(0, 0, w, h));
            content.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            content.UpdateLayout();
            var image = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            image.Render(content);
            if (Environment.GetEnvironmentVariable("SEAMLESS_CAPTURES") is not { Length: > 0 } dir) return;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(dir, name + ".png"));
            png.Save(file);
        }
    }
}
