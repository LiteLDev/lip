using System.Text.Json;

namespace Lip.Sdk;

/// The state file .lip/state.json of a workspace (protocol/state.json.5.scd).
public sealed record StateFile(
    int Format,
    string Side,
    string Platform,
    StateGame? Game,
    IReadOnlyList<StatePackage> Packages);

/// The game recorded in a state file (protocol/state.json.5.scd, game): BuildHint is "", "windows"
/// or "linux".
public sealed record StateGame(string Build, string BuildHint);

/// An installed package recorded in a state file (protocol/state.json.5.scd).
public sealed record StatePackage(
    PackageFile Manifest,
    string Variant,
    bool Explicit,
    string Ref,
    string? Commit,
    IReadOnlyList<string> Files,
    string? HooksConfirmed,
    IReadOnlyList<OverriddenFile> Overrides,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// A file of another installed package overridden by a package (protocol/state.json.5.scd).
public sealed record OverriddenFile(string Path, string Owner, string Backup, bool Executable);
