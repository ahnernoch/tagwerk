using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using Tagwerk.Core;

namespace Tagwerk;

public partial class LoginWindow : Window
{
    readonly SyncService sync;

    public LoginWindow(SyncService sync)
    {
        InitializeComponent();
        this.sync = sync;
        Theme.DarkTitleBar(this);
        Loaded += (_, _) => User.Focus();
    }

    void OnLink(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    async void OnOk(object sender, RoutedEventArgs e)
    {
        Error.Visibility = Visibility.Collapsed;
        Ok.IsEnabled = false;
        Ok.Content = L.T("Prüfe …");
        try
        {
            await sync.AddICloudAsync(User.Text, Pass.Password);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Error.Text = L.Err(ex is DavException ? ex.Message : "Verbindung fehlgeschlagen: " + ex.Message);
            Error.Visibility = Visibility.Visible;
        }
        finally
        {
            Ok.IsEnabled = true;
            Ok.Content = L.T("Verbinden");
        }
    }
}
