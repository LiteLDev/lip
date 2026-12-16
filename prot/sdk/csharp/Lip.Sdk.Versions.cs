// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Versions.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

namespace Lip.Sdk.Versions;

/// <summary>
/// A build of the game (prot/lip-sdk.3.scd, "versions", GameVersion; prot/lip-package.7.scd,
/// "Game versions"): the build as its list names it ("1.21.132.1"), its release ("1.21.132"),
/// its patch ("1.21.132-patch.1", or null for a build without one), its build hint ("windows",
/// "linux", or "" for the one the host chooses), and whether its list names it a preview.
/// </summary>
public sealed record GameVersion(
    string Build,
    string Release,
    string? Patch,
    string BuildHint,
    bool Preview = false) {
}
