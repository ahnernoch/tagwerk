using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Tagwerk;

/// <summary>
/// Symbol im Infobereich (Shell_NotifyIcon, ohne WinForms – spart RAM).
/// Benachrichtigungen laufen als „Balloon“ über dasselbe Symbol; Windows 10/11 zeigt sie als normale Benachrichtigung.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    const int WM_APP_TRAY = 0x8000 + 1;
    const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    const int NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    const int NIIF_USER = 0x4, NIIF_LARGE_ICON = 0x20;
    const int NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401, NIN_BALLOONUSERCLICK = 0x405;
    const int WM_CONTEXTMENU = 0x7B, WM_LBUTTONDBLCLK = 0x203;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CreateIconFromResourceEx(byte[] data, int len, bool icon, int ver, int cx, int cy, int flags);

    readonly HwndSource sink;
    readonly int taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly IntPtr small, large;
    bool added;

    /// <summary>Linksklick auf das Symbol.</summary>
    public event Action? Click;
    /// <summary>Rechtsklick: Menü füllen.</summary>
    public Func<IEnumerable<object>>? Menu;
    /// <summary>Klick auf die zuletzt gezeigte Benachrichtigung.</summary>
    public Action? BalloonClick;

    public TrayIcon()
    {
        sink = new HwndSource(new HwndSourceParameters("TagwerkTray") { Width = 0, Height = 0, WindowStyle = 0 });
        sink.AddHook(Hook);
        small = LoadIcon(GetSystemMetrics(49)); // SM_CXSMICON
        large = LoadIcon(GetSystemMetrics(11)); // SM_CXICON
        Add();
    }

    NOTIFYICONDATA Data(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = sink.Handle, uID = 1, uFlags = flags,
        uCallbackMessage = WM_APP_TRAY, hIcon = small, szTip = "Tagwerk", szInfo = "", szInfoTitle = "",
    };

    void Add()
    {
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        added = Shell_NotifyIcon(NIM_ADD, ref d);
        d.uVersion = 4;
        Shell_NotifyIcon(NIM_SETVERSION, ref d);
    }

    /// <summary>Windows-Benachrichtigung über das Infobereich-Symbol.</summary>
    public void Notify(string title, string text, Action? onClick)
    {
        BalloonClick = onClick;
        var d = Data(NIF_INFO);
        d.szInfoTitle = Cut(title, 63);
        d.szInfo = Cut(string.IsNullOrEmpty(text) ? " " : text, 255);
        d.dwInfoFlags = NIIF_USER | NIIF_LARGE_ICON;
        d.hBalloonIcon = large;
        if (!added) Add();
        Shell_NotifyIcon(NIM_MODIFY, ref d);
    }

    static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == taskbarCreated) { Add(); return IntPtr.Zero; } // Explorer neu gestartet
        if (msg != WM_APP_TRAY) return IntPtr.Zero;
        switch ((int)(lParam.ToInt64() & 0xFFFF))
        {
            case NIN_SELECT or NIN_KEYSELECT or WM_LBUTTONDBLCLK: Click?.Invoke(); break;
            case WM_CONTEXTMENU: ShowMenu(); break;
            case NIN_BALLOONUSERCLICK: BalloonClick?.Invoke(); break;
        }
        handled = true;
        return IntPtr.Zero;
    }

    void ShowMenu()
    {
        if (Menu == null) return;
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        foreach (var i in Menu()) menu.Items.Add(i);
        // ohne das schließt das Menü nicht, wenn man daneben klickt
        SetForegroundWindow(sink.Handle);
        menu.IsOpen = true;
    }

    /// <summary>Passende Größe aus Assets/icon.ico (PNG- oder BMP-Einträge).</summary>
    static IntPtr LoadIcon(int size)
    {
        try
        {
            using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/icon.ico")).Stream;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var b = ms.ToArray();
            int n = BitConverter.ToUInt16(b, 4);
            var entries = Enumerable.Range(0, n).Select(i =>
            {
                int o = 6 + 16 * i;
                int w = b[o] == 0 ? 256 : b[o];
                return (w, len: BitConverter.ToInt32(b, o + 8), off: BitConverter.ToInt32(b, o + 12));
            }).OrderBy(e => e.w).ToList();
            var best = entries.FirstOrDefault(e => e.w >= size);
            if (best.len == 0) best = entries[^1];
            var img = b.AsSpan(best.off, best.len).ToArray();
            return CreateIconFromResourceEx(img, img.Length, true, 0x00030000, size, size, 0);
        }
        catch { return IntPtr.Zero; }
    }

    public void Dispose()
    {
        var d = Data(0);
        Shell_NotifyIcon(NIM_DELETE, ref d);
        if (small != IntPtr.Zero) DestroyIcon(small);
        if (large != IntPtr.Zero) DestroyIcon(large);
        sink.Dispose();
    }
}
