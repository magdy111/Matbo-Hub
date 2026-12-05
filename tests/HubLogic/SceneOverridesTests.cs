using MatboHub.Services;

namespace HubLogic;

// Finding: un-favouriting (or clearing "used") in the panel or in the app did not stick,
// because the two sides were joined with "or".
public static class SceneOverridesTests
{
    static bool R(List<SceneOverrides.Override> o, bool app) => SceneOverrides.Resolve(o, "favourite", "S1", app);

    public static void All()
    {
        T.Run("favourite in the app, cleared in the panel: stays cleared", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", false);
            T.True(!R(o, true), "off");
            T.True(!R(o, true), "still off on the next pass");
        });

        T.Run("panel sets it, the app sets it, then clears it: the app's last word wins", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", true);
            T.True(R(o, false), "panel on");
            T.True(R(o, true), "app turned it on");
            T.True(!R(o, false), "app turned it off");
        });

        T.Run("panel clears an app favourite, the app clears and then sets it again: on", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", false);
            T.True(!R(o, true), "panel off");
            T.True(!R(o, false), "app cleared it too");
            T.True(R(o, true), "app set it again, so it is on");
        });

        T.Run("panel sets a favourite, nothing changes in the app: it stays on", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", true);
            for (var i = 0; i < 5; i++) T.True(R(o, false), "pass " + i);
        });

        T.Run("an unrelated pass does not undo the panel's change", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", false);
            for (var i = 0; i < 5; i++) T.True(!R(o, true), "pass " + i);
        });

        T.Run("a state file from an older Hub still counts (override with no app value yet)", () =>
        {
            var o = new List<SceneOverrides.Override> { new() { Kind = "favourite", Scene = "S1", Value = true } };
            T.True(R(o, false), "on");
            T.True(R(o, true), "app on too");
            T.True(!R(o, false), "app cleared it, so it is cleared");
        });

        T.Run("kinds and scenes are independent", () =>
        {
            var o = new List<SceneOverrides.Override>();
            SceneOverrides.Set(o, "favourite", "S1", false);
            T.True(SceneOverrides.Resolve(o, "used", "S1", true), "used untouched");
            T.True(SceneOverrides.Resolve(o, "favourite", "S2", true), "other scene untouched");
        });
    }
}
