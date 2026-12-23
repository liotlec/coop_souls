using System.Windows;
using System.Windows.Media;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

/// <summary>Chaque jeu a son métal : or, cuivre, argent, bronze vert, acier. Theme.xaml contient celui d'Elden Ring.</summary>
public static class Palette
{
    private static readonly string[] Keys = ["Ground", "Side", "Raised", "Ink", "Muted", "Bone", "Gold", "Line"];
    private static readonly Dictionary<string, string[]> Metals = new()
    {
        ["er"] = ["#1C170E", "#13100A", "#332A17", "#F7EFD9", "#D8CAA6", "#F0D58C", "#DCB65E", "#7D6A3D"],
        ["ds3"] = ["#1C100D", "#130A08", "#38201A", "#FAECE2", "#DFC0AF", "#F6B98C", "#DE8453", "#86523B"],
        ["dsr"] = ["#101A1E", "#0A1215", "#20343B", "#EBF4F3", "#B4C8CB", "#CFE5E5", "#A9C4C8", "#54747B"],
        ["ds2"] = ["#111B16", "#0B130F", "#21372B", "#EDF6E9", "#B9CDB8", "#CBE6C4", "#A6C9A4", "#557A5E"],
        ["ac6"] = ["#16191C", "#0E1113", "#2C3338", "#F2F4F4", "#BFC6CA", "#DDE2E4", "#BCC4C9", "#68737A"],
    };

    public static void Apply(ResourceDictionary to, GameDef game)
    {
        var colors = Metals[game.Id];
        for (var i = 0; i < Keys.Length; i++)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
            brush.Freeze();
            to[Keys[i]] = brush;
        }
    }

    private static readonly Dictionary<string, Brush> Drawings = [];

    /// <summary>L'illustration du jeu, cadrée au centre et coupée sur les côtés. Chargée au premier affichage.</summary>
    public static Brush Art(GameDef game)
    {
        if (Drawings.TryGetValue(game.Id, out var known)) return known;
        var drawing = (Drawing)Application.LoadComponent(new Uri($"/SeamlessLauncher;component/Art/{game.Id}.xaml", UriKind.Relative));
        var brush = new DrawingBrush(drawing) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return Drawings[game.Id] = brush;
    }
}
