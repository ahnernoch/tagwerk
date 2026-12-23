using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Tagwerk;

/// <summary>Hell/Dunkel wie in src/index.css (morgen.so-Stil).</summary>
public static class Theme
{
    public static bool Dark { get; private set; }

    public static bool SystemIsDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    static readonly Dictionary<string, (string light, string dark)> Colors = new()
    {
        ["Bg"] = ("#f7f6f3", "#17181b"),
        ["Panel"] = ("#ffffff", "#1f2024"),
        ["Line"] = ("#e7e5e0", "#303238"),
        ["Line2"] = ("#f0eee9", "#26282d"),
        ["Text"] = ("#22252b", "#e8e9ec"),
        ["Muted"] = ("#7d828c", "#8e939d"),
        ["Accent"] = ("#3d5afe", "#7088ff"),
        ["AccentSoft"] = ("#e8ecff", "#283158"),
        ["Off"] = ("#faf9f7", "#1b1c20"),
    };

    public static void Apply(bool dark)
    {
        Dark = dark;
        var res = Application.Current.Resources;
        foreach (var (key, (l, d)) in Colors)
        {
            var b = new SolidColorBrush(Parse(dark ? d : l));
            b.Freeze();
            res[key] = b;
        }
        foreach (Window w in Application.Current.Windows) DarkTitleBar(w);
    }

    public static Color Parse(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Color.FromRgb(0xa2, 0x59, 0xd9); }
    }

    public static Color Brush(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;

    /// <summary>Farbe mit dem Hintergrund mischen (wie color-mix in CSS).</summary>
    public static Color Mix(Color c, Color bg, double amount) => Color.FromRgb(
        (byte)Math.Round(c.R * amount + bg.R * (1 - amount)),
        (byte)Math.Round(c.G * amount + bg.G * (1 - amount)),
        (byte)Math.Round(c.B * amount + bg.B * (1 - amount)));

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Titelleiste passend zum Theme (Windows 10 1809+/11).</summary>
    public static void DarkTitleBar(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) { w.SourceInitialized += (_, _) => DarkTitleBar(w); return; }
        int on = Dark ? 1 : 0;
        try { DwmSetWindowAttribute(h, 20, ref on, sizeof(int)); } catch { }
    }
}
