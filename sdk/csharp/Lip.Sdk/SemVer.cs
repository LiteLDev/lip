namespace Lip.Sdk;

/// A parsed SemVer 2.0.0 version (protocol/lip-sdk.3.scd, "Lip").
public sealed record SemVer(
    long Major,
    long Minor,
    long Patch,
    IReadOnlyList<string> Prerelease,
    IReadOnlyList<string> Build);
