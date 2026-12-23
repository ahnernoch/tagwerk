using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace Tagwerk;

public partial class App : Application
{
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    protected override void OnStartup(StartupEventArgs e)
    {
        // Oberfläche vorerst deutsch (Englisch kommt in Phase 5)
        CultureInfo.DefaultThreadCurrentCulture = De;
        CultureInfo.DefaultThreadCurrentUICulture = De;
        Thread.CurrentThread.CurrentCulture = De;
        Thread.CurrentThread.CurrentUICulture = De;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(De.IetfLanguageTag)));

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(ex.Exception.Message, "Tagwerk – Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        base.OnStartup(e);
        Theme.Apply(Theme.SystemIsDark());
        var w = new MainWindow();
        MainWindow = w;
        w.Show();
    }
}
