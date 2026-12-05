namespace MatboHub.Services;

// Log.cs reports crashes through these two. The tests never reach them.
internal static class AutoReport
{
    public static void Failure(string kind, string app, string detail, bool waitForSend) { }
}

internal static class NativeMessageBox
{
    public static void ShowError(string text) { }
}
