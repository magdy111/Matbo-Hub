using System;
using System.Runtime.InteropServices;

namespace MatboHub.Services;

/// <summary>
/// A plain Win32 message box. Used when the app fails before or while it builds
/// its UI, where a XAML dialog cannot be shown.
/// </summary>
public static class NativeMessageBox
{
    private const uint MB_ICONERROR = 0x00000010;
    private const uint MB_ICONQUESTION = 0x00000020;
    private const uint MB_ICONINFORMATION = 0x00000040;
    private const uint MB_SETFOREGROUND = 0x00010000;
    private const uint MB_YESNO = 0x00000004;
    private const uint MB_RIGHT = 0x00080000;
    private const uint MB_RTLREADING = 0x00100000;
    private const int IdYes = 6;

    /// <summary>Right-aligned, right-to-left text when the Hub is in Arabic.</summary>
    private static uint Direction => Localization.IsArabic ? MB_RIGHT | MB_RTLREADING : 0;

    public static void ShowError(string text, string caption = "MatboHub")
    {
        try
        {
            MessageBoxW(IntPtr.Zero, text, caption, MB_ICONERROR | MB_SETFOREGROUND | Direction);
        }
        catch
        {
            // nothing left to do; the log file is the fallback
        }
    }

    /// <summary>
    /// A yes/no question with no window behind it, for the modes that run without the Hub's
    /// UI - a removal started from Settings > Apps, where there is nothing to host a dialog.
    /// </summary>
    public static bool Confirm(string text, string caption = "MatboHub")
    {
        try
        {
            return MessageBoxW(IntPtr.Zero, text, caption, MB_YESNO | MB_ICONQUESTION | MB_SETFOREGROUND | Direction) == IdYes;
        }
        catch
        {
            return false;
        }
    }

    public static void ShowInfo(string text, string caption = "MatboHub")
    {
        try
        {
            MessageBoxW(IntPtr.Zero, text, caption, MB_ICONINFORMATION | MB_SETFOREGROUND | Direction);
        }
        catch
        {
            // the log is the fallback
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
