using System;
using System.Runtime.InteropServices;

namespace AppsHub.Services;

/// <summary>
/// A plain Win32 message box. Used when the app fails before or while it builds
/// its UI, where a XAML dialog cannot be shown.
/// </summary>
public static class NativeMessageBox
{
    private const uint MB_ICONERROR = 0x00000010;
    private const uint MB_SETFOREGROUND = 0x00010000;

    public static void ShowError(string text, string caption = "AppsHub")
    {
        try
        {
            MessageBoxW(IntPtr.Zero, text, caption, MB_ICONERROR | MB_SETFOREGROUND);
        }
        catch
        {
            // nothing left to do; the log file is the fallback
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
