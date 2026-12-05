using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MatboHub.Services;

namespace HubLogic;

// Audit item 13: state files were written in place with no lock.
public static class SafeFileTests
{
    public static void All()
    {
        T.Run("SafeFile writes a new file and replaces an existing one, leaving no temp file", () =>
        {
            var dir = Directory.CreateTempSubdirectory().FullName;
            var f = Path.Combine(dir, "a.json");
            SafeFile.WriteAll(f, "one"); SafeFile.WriteAll(f, "two");
            T.Eq("two", File.ReadAllText(f), "content");
            T.Eq(1, Directory.GetFiles(dir).Length, "files");
        });

        T.Run("parallel saves never leave a torn file", () =>
        {
            var dir = Directory.CreateTempSubdirectory().FullName;
            var f = Path.Combine(dir, "a.json");
            var a = new string('a', 200000); var b = new string('b', 200000);
            Parallel.For(0, 40, i => SafeFile.WriteAll(f, i % 2 == 0 ? a : b));
            var text = File.ReadAllText(f);
            T.True(text == a || text == b, "whole");
            T.Eq(1, Directory.GetFiles(dir).Length, "files");
        });

        T.Run("a loaded list matches ids without regard to case", () =>
        {
            var d = SafeFile.IgnoreCase(new Dictionary<string, int> { ["Matbo-Hub"] = 1 });
            T.True(d.ContainsKey("matbo-hub"), "ci");
        });
    }
}
