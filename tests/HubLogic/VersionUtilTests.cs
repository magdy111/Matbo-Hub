using MatboHub.Services;

namespace HubLogic;

// Audit item 14: prerelease versions compared equal to their release.
public static class VersionUtilTests
{
    public static void All()
    {
        T.Run("a release is newer than its prerelease", () =>
        {
            T.Eq(1, VersionUtil.Compare("1.2.0", "1.2.0-beta.1"), "rel>pre");
            T.Eq(-1, VersionUtil.Compare("1.2.0-beta.1", "1.2.0"), "pre<rel");
        });
        T.Run("prereleases order by their parts", () =>
        {
            T.Eq(-1, VersionUtil.Compare("1.2.0-beta.2", "1.2.0-beta.10"), "numeric");
            T.Eq(-1, VersionUtil.Compare("1.2.0-alpha", "1.2.0-beta"), "text");
            T.Eq(0, VersionUtil.Compare("1.2.0-beta.1", "1.2.0-beta.1"), "equal");
        });
        T.Run("plain versions and build metadata behave as before", () =>
        {
            T.Eq(1, VersionUtil.Compare("0.1.32", "0.1.9"), "numeric");
            T.Eq(0, VersionUtil.Compare("v1.0", "1.0.0"), "padding");
            T.Eq(0, VersionUtil.Compare("1.0.0+abc", "1.0.0"), "build");
        });
    }
}
