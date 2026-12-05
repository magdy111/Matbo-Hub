namespace HubLogic;

public static class T
{
    public static int Failures;
    public static int Passed;

    public static void Run(string name, Action body)
    {
        try { body(); Passed++; Console.WriteLine("ok    " + name); }
        catch (Exception ex) { Failures++; Console.WriteLine("FAIL  " + name + "\n      " + ex.Message); }
    }

    public static void True(bool condition, string what)
    {
        if (!condition) throw new Exception("expected: " + what);
    }

    public static void Eq<TV>(TV expected, TV actual, string what)
    {
        if (!EqualityComparer<TV>.Default.Equals(expected, actual))
            throw new Exception($"{what}: expected '{expected}', got '{actual}'");
    }

    public static string TempDir(string tag)
    {
        var d = Path.Combine(Path.GetTempPath(), "hublogic-" + tag + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }
}
