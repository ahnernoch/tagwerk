using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Tagwerk;

/// <summary>WPF zeichnet Emojis nur schwarz-weiß – darum das Geschenk für Geburtstage als kleine farbige Grafik.</summary>
public static class Icons
{
    public const string GiftEmoji = "🎁";

    public static readonly DrawingImage Gift = MakeGift();

    static DrawingImage MakeGift()
    {
        static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        var red = B("#e5484d"); var dark = B("#c13a3f"); var gold = B("#ffc53d");
        var g = new DrawingGroup();
        // Schleife
        g.Children.Add(new GeometryDrawing(gold, null, Geometry.Parse("M8,4 C6,0 2,1 3.5,3.6 C4.2,4.6 6.5,4.4 8,4 Z M8,4 C10,0 14,1 12.5,3.6 C11.8,4.6 9.5,4.4 8,4 Z")));
        // Deckel und Paket
        g.Children.Add(new GeometryDrawing(red, null, new RectangleGeometry(new Rect(1, 4, 14, 3.5), 0.8, 0.8)));
        g.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(2, 7.5, 12, 7.5), 0.8, 0.8)));
        // Band
        g.Children.Add(new GeometryDrawing(gold, null, new RectangleGeometry(new Rect(7, 4, 2, 11))));
        g.Freeze();
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }

    /// <summary>Titel in einen TextBlock setzen; „🎁 “ am Anfang wird zur farbigen Grafik.</summary>
    public static TextBlock Title(this TextBlock t, string title)
    {
        t.Inlines.Clear();
        if (title.StartsWith(GiftEmoji))
        {
            double size = Math.Round(t.FontSize * 1.05);
            var img = new Image { Source = Gift, Width = size, Height = size, Margin = new Thickness(0, 0, 4, -2) };
            t.Inlines.Add(new InlineUIContainer(img) { BaselineAlignment = BaselineAlignment.Center });
            t.Inlines.Add(new Run(title[GiftEmoji.Length..].TrimStart()));
        }
        else t.Inlines.Add(new Run(title));
        return t;
    }
}
