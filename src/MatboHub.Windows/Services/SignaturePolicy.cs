namespace MatboHub.Services;

/// <summary>
/// The place the signature check goes once builds are signed. It runs after the checksum has
/// passed and before anything is handed to the installer, for both builds.
///
/// PENDING: no build is signed yet, so this accepts everything and the checksum stays the only
/// check. When signing exists, replace the body with a check that the file carries a valid
/// signature from the publisher certificate (and refuse otherwise), and flip Pending to false.
/// Nothing else has to change: every download already passes through here.
/// </summary>
public static class SignaturePolicy
{
    public const bool Pending = true;

    public static bool Verify(string filePath, out string reason)
    {
        reason = "";
        if (Pending) return true;

        // Signature check goes here.
        reason = "The build is not signed by the publisher";
        return false;
    }
}
