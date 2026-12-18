// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Modpack (prot/lip-sdk.3.scd, "modpack").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

using Lip.Sdk.Host;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Versions;

namespace Lip.Sdk.Modpack;

/// <summary>
/// Operations of the module modpack (prot/lip-sdk.3.scd, "modpack"; prot/lip-pkg.1.scd, "lip pkg
/// export").
/// </summary>
public static class Modpack {
  /// <summary>
  /// Plans what exporting workspace with state and game shares as a modpack.
  /// </summary>
  public static Task<ModpackPlan> PlanAsync(
      string workspace,
      StateFile state,
      GameVersion game,
      PlanOptions? options = null,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Directory overrides for Modpack.PlanAsync (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public sealed record PlanOptions(
    string BehaviorPacks = "",
    string ResourcePacks = "",
    string SkinPacks = "",
    string Worlds = "");

/// <summary>
/// What a ModpackItem represents (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public enum Kind {
  Dependency,
  Mod,
  BehaviorPack,
  ResourcePack,
  SkinPack,
  World,
  Config,
  File,
}

/// <summary>
/// One exportable item in a ModpackPlan (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public sealed record ModpackItem(
    string Id,
    Kind Kind,
    string Name,
    string? Detail,
    long Size,
    IReadOnlyList<string> Files,
    bool Required,
    string? Owner);

/// <summary>
/// Metadata written into an exported modpack's lip.toml (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public sealed record ModpackMeta(string Id, string Version, string Name, string Description);

/// <summary>
/// Export plan returned by Modpack.PlanAsync (prot/lip-sdk.3.scd, "modpack").
/// </summary>
public sealed class ModpackPlan {
  internal ModpackPlan() => throw null!;

  public IReadOnlyList<ModpackItem> Items { get; }

  public GameVersion Game { get; }

  public string? Loader { get; }

  /// <summary>
  /// Generates the lip.toml bytes of the modpack with item ids in excluded left out.
  /// </summary>
  public byte[] Manifest(
      IReadOnlyList<string> excluded,
      ModpackMeta meta,
      string platform) => throw null!;

  /// <summary>
  /// Writes the modpack archive for workspace to output, leaving out item ids in excluded.
  /// </summary>
  public Task WriteAsync(
      string workspace,
      IReadOnlyList<string> excluded,
      ModpackMeta meta,
      string output,
      IReporter? reporter = null,
      CancellationToken cancellationToken = default) => throw null!;
}
