using MatboHub.Services;

namespace HubLogic;

// Audit item 15: library.json was rewritten on every pass because its stamp changes.
public static class LibraryTextTests
{
    public static void All()
    {
        T.Run("a library that differs only in its stamp is unchanged", () =>
        {
            T.True(LibraryText.SameContent("{\"schema\":1,\"updatedAt\":\"a\",\"scenes\":[]}", "{\"schema\":1,\"updatedAt\":\"b\",\"scenes\":[]}"), "same");
        });
        T.Run("a real difference is still a change", () =>
        {
            T.True(!LibraryText.SameContent("{\"updatedAt\":\"a\",\"scenes\":[]}", "{\"updatedAt\":\"a\",\"scenes\":[1]}"), "diff");
        });
        T.Run("an unreadable old file counts as changed", () =>
        {
            T.True(!LibraryText.SameContent("{broken", "{\"scenes\":[]}"), "bad");
        });
    }
}
