using System.Windows;

namespace SeamlessLauncher;

/// <summary>Certaines archives contiennent plusieurs versions du même mod : une seule doit être chargée.</summary>
public partial class VariantWindow : Window
{
    private const string Here = "(racine de l'archive)";
    public string? Choice { get; private set; }

    public VariantWindow(string file, IReadOnlyList<string> roots)
    {
        InitializeComponent();
        Question.Text = $"« {file} » en contient plusieurs. Choisis-en une ; tu pourras ajouter le fichier une deuxième fois si le mod demande d'en combiner.";
        Choices.ItemsSource = roots.Select(r => r == "" ? Here : r.TrimEnd('/')).ToList();
    }

    private void OnChoose(object sender, RoutedEventArgs e)
    {
        var text = (string)((FrameworkElement)sender).DataContext;
        Choice = text == Here ? "" : text + "/";
        DialogResult = true;
    }
}
