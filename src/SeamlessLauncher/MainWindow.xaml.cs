using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SeamlessLauncher;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;

        vm.PickFolder = g =>
        {
            var d = new OpenFolderDialog { Title = $"Dossier de {g.Name}" };
            return d.ShowDialog(this) == true ? d.FolderName : null;
        };
        vm.PickZip = g =>
        {
            var d = new OpenFileDialog { Title = $"Zip Seamless Co-op de {g.Name}", Filter = "Archive zip|*.zip" };
            return d.ShowDialog(this) == true ? d.FileName : null;
        };
        vm.Mods.PickArchive = g =>
        {
            var d = new OpenFileDialog { Title = $"Mod pour {g.Name}", Filter = "Mods|*.zip;*.7z;*.rar" };
            return d.ShowDialog(this) == true ? d.FileName : null;
        };
        vm.Mods.PickVariant = (file, roots) =>
        {
            var d = new VariantWindow(file, roots) { Owner = this };
            return d.ShowDialog() == true ? d.Choice : null;
        };
        vm.Confirm = q => MessageBox.Show(this, q, "Seamless Launcher", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        vm.CopyText = t =>
        {
            try { Clipboard.SetDataObject(t, true); return true; }
            catch (ExternalException) { return false; }
        };

        vm.PropertyChanged += SyncPassword;
        SyncPassword(null, new(""));
        _poll.Tick += (_, _) => vm.PollGames();
        Loaded += async (_, _) => { _poll.Start(); vm.PollGames(); await vm.StartAsync(); };
        Closed += (_, _) => _poll.Stop();
        SourceInitialized += (_, _) =>
        {
            var on = 1; // barre de titre sombre
            _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        };
    }

    // L'illustration prend la place libre ; dans une petite fenêtre, la page défile.
    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Hero.Height = Math.Clamp(Page.ActualHeight - Details.ActualHeight - Details.Margin.Top - Details.Margin.Bottom, 350, 460);
        Art.Width = Math.Min(Hero.Height * 1.55, Page.ActualWidth * 0.62);
    }

    private void OnLinkKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ((TextBox)sender).GetBindingExpression(TextBox.TextProperty).UpdateSource();
    }

    // PasswordBox n'accepte pas de liaison : on recopie à la main, dans les deux sens.
    private void OnHiddenChanged(object sender, RoutedEventArgs e)
    {
        if (Hidden.Password != _vm.Group.Password) _vm.Group.Password = Hidden.Password;
    }

    private void SyncPassword(object? sender, PropertyChangedEventArgs e)
    {
        if (Hidden.Password != _vm.Group.Password) Hidden.Password = _vm.Group.Password;
        Hidden.Visibility = _vm.ShowPassword ? Visibility.Hidden : Visibility.Visible;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
