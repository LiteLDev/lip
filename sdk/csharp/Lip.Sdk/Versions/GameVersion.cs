namespace Lip.Sdk.Versions;

/// A build of the game (protocol/lip-sdk.3.scd, "versions", GameVersion; protocol/lip-package.7.scd,
/// "Game versions"): the build as its list names it ("1.21.132.1"), its release ("1.21.132"),
/// its patch ("1.21.132-patch.1", or null for a build without one), its build hint ("windows",
/// "linux", or "" for the one the host chooses), and whether its list names it a preview.
public sealed record GameVersion(
    string Build, string Release, string? Patch, string BuildHint, bool Preview = false);
