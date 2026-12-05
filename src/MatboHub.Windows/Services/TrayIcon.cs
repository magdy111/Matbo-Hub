using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MatboHub.Services;

/// <summary>
/// Minimal tray icon built on Shell_NotifyIcon. It owns a message-only window
/// that receives the icon's callbacks, so it does not touch the main window's
/// message loop.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int WM_APP = 0x8000;
    private const int WM_TRAYICON = WM_APP + 1;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_CONTEXTMENU = 0x007B;
    private const int WM_SETTINGCHANGE = 0x001A;

    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;

    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;

    private const int MF_STRING = 0x00000000;
    private const int MF_SEPARATOR = 0x00000800;
    private const int TPM_RIGHTBUTTON = 0x0002;
    private const int TPM_RETURNCMD = 0x0100;
    private const int TPM_NONOTIFY = 0x0080;

    private const int ID_OPEN = 1001;
    private const int ID_CHECK = 1002;
    private const int ID_EXIT = 1003;

    private const int IDI_APPLICATION = 32512;
    private const int IMAGE_ICON = 1;
    private const int LR_LOADFROMFILE = 0x00000010;
    private const int LR_DEFAULTSIZE = 0x00000040;

    private const int HWND_MESSAGE = -3;

    private const int KEY_READ = 0x20019;
    private const int REG_DWORD = 4;

    private static readonly IntPtr HKEY_CURRENT_USER = new(unchecked((int)0x80000001));

    private static WndProcDelegate? _wndProc;   // keep the delegate alive for the window's lifetime

    private IntPtr _hwnd = IntPtr.Zero;
    private IntPtr _icon = IntPtr.Zero;
    private IntPtr _baseIcon = IntPtr.Zero;
    private IntPtr _updateIcon = IntPtr.Zero;
    private bool _baseFromFile;
    private bool _updateFromFile;
    private bool _updateAvailable;
    private bool _added;

    public event EventHandler? OpenRequested;
    public event EventHandler? CheckRequested;
    public event EventHandler? ExitRequested;

    public string Tooltip { get; private set; } = "Matbo's Hub";

    public void Show(string tooltip)
    {
        Tooltip = tooltip;
        if (_hwnd == IntPtr.Zero) CreateWindow();
        _icon = BaseIcon();
        AddOrModifyIcon();
    }

    public void SetTooltip(string tooltip)
    {
        Tooltip = tooltip;
        if (_added) AddOrModifyIcon();
    }

    private void CreateWindow()
    {
        var instance = GetModuleHandle(null);
        _wndProc = WindowProc;

        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = instance,
            lpszClassName = "MatboHubTrayWindow"
        };

        var atom = RegisterClassEx(ref wc);
        if (atom == 0)
        {
            Log.Warn($"RegisterClassEx failed: {Marshal.GetLastWin32Error()}");
        }

        _hwnd = CreateWindowEx(0, wc.lpszClassName, "MatboHubTray", 0, 0, 0, 0, 0,
            new IntPtr(HWND_MESSAGE), IntPtr.Zero, instance, IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
        {
            Log.Error($"Tray window could not be created: {Marshal.GetLastWin32Error()}");
        }
    }

    /// <summary>
    /// The notification area is dark by default and light when the person uses light mode,
    /// so the icon comes in two colourways. A missing file falls back to the full-colour
    /// app icon, and that to the Windows default, so the tray is never empty.
    /// </summary>
    private IntPtr BaseIcon()
    {
        if (_baseIcon != IntPtr.Zero) return _baseIcon;

        var light = LightTaskbarSetting();
        var names = light is null
            ? new[] { "hub.ico", "tray-light.ico" }
            : light.Value != 0
                ? new[] { "tray-dark.ico", "hub.ico" }
                : new[] { "tray-light.ico", "hub.ico" };

        foreach (var name in names)
        {
            var handle = LoadIconFile(name);
            if (handle != IntPtr.Zero)
            {
                _baseIcon = handle;
                _baseFromFile = true;
                Log.Info($"Tray: using {name} (light taskbar: {(light is null ? "unknown" : light.Value.ToString())})");
                return _baseIcon;
            }
        }

        _baseIcon = LoadIcon(IntPtr.Zero, new IntPtr(IDI_APPLICATION));
        _baseFromFile = false;
        Log.Warn("Tray: no icon file was found, falling back to the Windows default icon");
        return _baseIcon;
    }

    private IntPtr UpdateIcon()
    {
        if (_updateIcon != IntPtr.Zero) return _updateIcon;
        _updateIcon = LoadIconFile("hub-update.ico");
        _updateFromFile = _updateIcon != IntPtr.Zero;
        return _updateIcon;
    }

    private static IntPtr LoadIconFile(string name)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", name);
            if (!File.Exists(path)) return IntPtr.Zero;
            return LoadImage(IntPtr.Zero, path, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
        }
        catch (Exception ex)
        {
            Log.Warn($"Tray: {name} could not be loaded: {ex.Message}");
            return IntPtr.Zero;
        }
    }

    /// <summary>Swaps in the update badge, or back to the normal icon. Silent if the badge is missing.</summary>
    public void SetUpdateAvailable(bool available)
    {
        if (_updateAvailable == available) return;
        _updateAvailable = available;

        var next = available ? UpdateIcon() : BaseIcon();
        if (next == IntPtr.Zero || next == _icon) return;

        _icon = next;
        if (_added) AddOrModifyIcon();
        Log.Info($"Tray: icon switched to {(available ? "the update badge" : "the normal icon")}");
    }

    /// <summary>Windows changed the taskbar theme while the Hub was running.</summary>
    private void RefreshThemeIcon()
    {
        if (_updateAvailable) return;

        var previous = _baseIcon;
        var previousFromFile = _baseFromFile;
        _baseIcon = IntPtr.Zero;
        _baseFromFile = false;

        var next = BaseIcon();
        if (next == IntPtr.Zero) return;

        _icon = next;
        if (_added) AddOrModifyIcon();

        if (previous != IntPtr.Zero && previous != next && previousFromFile)
        {
            DestroyIcon(previous);
        }
    }

    /// <summary>1 when the taskbar is light, 0 when it is dark, null when Windows does not say.</summary>
    private static int? LightTaskbarSetting()
    {
        try
        {
            if (RegOpenKeyExW(HKEY_CURRENT_USER,
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    0, KEY_READ, out var key) != 0)
            {
                return null;
            }

            try
            {
                var data = new byte[4];
                var size = data.Length;
                if (RegQueryValueExW(key, "SystemUsesLightTheme", IntPtr.Zero, out var type, data, ref size) != 0)
                {
                    return null;
                }
                if (type != REG_DWORD || size < 4) return null;
                return BitConverter.ToInt32(data, 0);
            }
            finally
            {
                RegCloseKey(key);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Tray: the taskbar theme could not be read: {ex.Message}");
            return null;
        }
    }

    private void AddOrModifyIcon()
    {
        if (_hwnd == IntPtr.Zero) return;

        var data = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _icon,
            szTip = Tooltip
        };

        var wasAdded = _added;
        var ok = Shell_NotifyIcon(wasAdded ? NIM_MODIFY : NIM_ADD, ref data);
        if (ok)
        {
            _added = true;
            Log.Info($"Tray icon {(wasAdded ? "updated" : "added")}: {Tooltip}");
        }
        else
        {
            Log.Warn($"Shell_NotifyIcon failed: {Marshal.GetLastWin32Error()}");
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_SETTINGCHANGE)
        {
            RefreshThemeIcon();
            return DefWindowProc(hwnd, msg, wParam, lParam);
        }

        if (msg == WM_TRAYICON)
        {
            var mouse = (int)lParam.ToInt64() & 0xFFFF;
            if (mouse == WM_LBUTTONDBLCLK)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;
            }
            if (mouse == WM_RBUTTONUP || mouse == WM_CONTEXTMENU)
            {
                ShowMenu();
                return IntPtr.Zero;
            }
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;
        try
        {
            AppendMenu(menu, MF_STRING, ID_OPEN, "Open Matbo's Hub");
            AppendMenu(menu, MF_STRING, ID_CHECK, "Check for updates");
            AppendMenu(menu, MF_SEPARATOR, 0, null);
            AppendMenu(menu, MF_STRING, ID_EXIT, "Exit");

            GetCursorPos(out var point);
            SetForegroundWindow(_hwnd);
            var command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY,
                point.X, point.Y, 0, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero);

            switch (command)
            {
                case ID_OPEN:
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case ID_CHECK:
                    CheckRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case ID_EXIT:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_added && _hwnd != IntPtr.Zero)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwnd,
                uID = 1
            };
            Shell_NotifyIcon(NIM_DELETE, ref data);
            _added = false;
        }
        _icon = IntPtr.Zero;
        ReleaseIcon(ref _baseIcon, _baseFromFile);
        ReleaseIcon(ref _updateIcon, _updateFromFile);
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }

    private static void ReleaseIcon(ref IntPtr handle, bool fromFile)
    {
        if (handle == IntPtr.Zero) return;
        if (fromFile) DestroyIcon(handle);
        handle = IntPtr.Zero;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;

        public uint dwState;
        public uint dwStateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;

        public uint uTimeoutOrVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;

        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName,
        int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(IntPtr instance, string name, int type, int cx, int cy, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool AppendMenu(IntPtr menu, int flags, int id, string? text);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int TrackPopupMenu(IntPtr menu, int flags, int x, int y, int reserved, IntPtr hwnd, IntPtr rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegOpenKeyExW(IntPtr key, string subKey, int options, int rights, out IntPtr result);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegQueryValueExW(IntPtr key, string valueName, IntPtr reserved, out int type, byte[] data, ref int size);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegCloseKey(IntPtr key);
}
