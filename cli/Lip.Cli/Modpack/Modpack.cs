using System.IO.Abstractions;
using System.Text;
using Lip.Cli.Internal;
using Lip.Sdk;
using Lip.Sdk.Host;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;
using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Cli.Modules.Modpack;

/// Operations of the CLI modpack exporter (protocol/lip-pkg.1.scd, "lip pkg export").
public static class Modpack {
  public static Task<ModpackPlan> PlanAsync(
      string workspace,
      StateFile state,
      GameVersion game,
      PlanOptions? options = null,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(workspace);
    ArgumentNullException.ThrowIfNull(state);
    ArgumentNullException.ThrowIfNull(game);
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Modpack planning was cancelled.");
    }

    try {
      IFileSystem fs = CliFileSystem.ForPath(workspace);
      string gameBuildHint = state.Side == "client" ? "" : (game.BuildHint.Length > 0 ? game.BuildHint : "windows");
      static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
      InternalModpackPlan internalPlan = ModpackExport.Plan(
          fs,
          workspace,
          state,
          new ModpackOptions(
              GameBuildHint: gameBuildHint,
              Game: game.Patch ?? game.Release,
              WorldsDirectory: NonEmpty(options?.Worlds),
              BehaviorPacksDirectory: NonEmpty(options?.BehaviorPacks),
              ResourcePacksDirectory: NonEmpty(options?.ResourcePacks),
              SkinPacksDirectory: NonEmpty(options?.SkinPacks)));
      string? loader = state.Packages
          .FirstOrDefault(p => CliPackageNames.AreEqual(p.Manifest.Id, CliDepKinds.LoaderId))
          ?.Manifest.Version;
      List<ModpackItem> items = MapItems(internalPlan);
      return Task.FromResult(new ModpackPlan(internalPlan, items, game, loader));
    }
    catch (LipException) {
      throw;
    }
    catch (FormatException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  private static List<ModpackItem> MapItems(InternalModpackPlan plan) {
    Dictionary<string, IReadOnlyList<string>> filesByPath = new(StringComparer.Ordinal);
    foreach (ExportedDirectory dir in plan.Mods
        .Concat(plan.Packs)
        .Concat(plan.Addons.SelectMany(a => a.Packs))
        .Concat(plan.Worlds)) {
      filesByPath[dir.Path] = [.. dir.Files.Select(f => $"{dir.Path}/{f}")];
    }

    List<ModpackItem> items = [];
    foreach (PinnedPackage dep in plan.Pinned) {
      string id = dep.Identity.Split('#')[0];
      if (CliDepKinds.IsGameId(id)) {
        continue;
      }

      bool required = CliPackageNames.AreEqual(id, CliDepKinds.LoaderId);
      items.Add(new ModpackItem(
          "dependency:" + dep.Identity,
          Kind.Dependency,
          Ids.DisplayId(dep.Identity),
          dep.Version,
          0,
          [],
          Required: required,
          Owner: null));
    }

    foreach (InternalModpackItem item in plan.Items) {
      Kind kind = item.Kind switch {
        ModpackItemKind.Mod => Kind.Mod,
        ModpackItemKind.BehaviorPack => Kind.BehaviorPack,
        ModpackItemKind.ResourcePack => Kind.ResourcePack,
        ModpackItemKind.SkinPack => Kind.SkinPack,
        ModpackItemKind.World => Kind.World,
        ModpackItemKind.Config => Kind.Config,
        _ => Kind.File,
      };
      IReadOnlyList<string> files = filesByPath.TryGetValue(item.Path, out IReadOnlyList<string>? dirFiles)
          ? dirFiles
          : [item.Path];
      items.Add(new ModpackItem(
          item.Id,
          kind,
          item.Name,
          item.Path,
          item.Size,
          files,
          Required: false,
          item.Owner));
    }

    return items;
  }
}

public sealed record PlanOptions(
    string BehaviorPacks = "",
    string ResourcePacks = "",
    string SkinPacks = "",
    string Worlds = "");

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

public sealed record ModpackItem(
    string Id,
    Kind Kind,
    string Name,
    string? Detail,
    long Size,
    IReadOnlyList<string> Files,
    bool Required,
    string? Owner);

public sealed record ModpackMeta(string Id, string Version, string Name, string Description);

public sealed class ModpackPlan {
  private readonly InternalModpackPlan _inner;

  internal ModpackPlan(
      InternalModpackPlan inner,
      IReadOnlyList<ModpackItem> items,
      GameVersion game,
      string? loader) {
    _inner = inner;
    Items = items;
    Game = game;
    Loader = loader;
  }

  public IReadOnlyList<ModpackItem> Items { get; }

  public GameVersion Game { get; }

  public string? Loader { get; }

  public byte[] Manifest(
      IReadOnlyList<string> excluded,
      ModpackMeta meta,
      string platform) {
    ArgumentNullException.ThrowIfNull(excluded);
    ArgumentNullException.ThrowIfNull(meta);
    ArgumentNullException.ThrowIfNull(platform);
    try {
      InternalModpackPlan withPlatform = string.IsNullOrEmpty(platform)
          ? _inner
          : _inner with { Platform = platform };
      HashSet<string> excludedSet = new(excluded, StringComparer.Ordinal);
      ModpackOptions options = new(
          Id: string.IsNullOrEmpty(meta.Id) ? null : meta.Id,
          Version: string.IsNullOrEmpty(meta.Version) ? null : meta.Version,
          Name: string.IsNullOrEmpty(meta.Name) ? null : meta.Name);
      string toml = ModpackExport.Manifest(withPlatform, excludedSet, options);
      return Encoding.UTF8.GetBytes(toml);
    }
    catch (FormatException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  public async Task WriteAsync(
      string workspace,
      IReadOnlyList<string> excluded,
      ModpackMeta meta,
      string output,
      IReporter? reporter = null,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(workspace);
    ArgumentNullException.ThrowIfNull(excluded);
    ArgumentNullException.ThrowIfNull(meta);
    ArgumentNullException.ThrowIfNull(output);
    try {
      IFileSystem fs = CliFileSystem.ForPath(workspace);
      if (fs.File.Exists(fs.Path.Join(workspace, PackageFile.JournalFileName))) {
        throw new LipException(
            ErrorCodes.PkgOperationFailed,
            "An operation on this workspace was interrupted, so its files may be half changed.");
      }

      HashSet<string> excludedSet = new(excluded, StringComparer.Ordinal);
      InternalModpackPlan selected = ModpackExport.Select(_inner, excludedSet);
      ModpackOptions options = new(
          Id: string.IsNullOrEmpty(meta.Id) ? null : meta.Id,
          Version: string.IsNullOrEmpty(meta.Version) ? null : meta.Version,
          Name: string.IsNullOrEmpty(meta.Name) ? null : meta.Name);
      string rendered = ModpackExport.Manifest(_inner, excludedSet, options);
      InternalModpackPlan finalPlan = selected with {
        Id = options.Id ?? selected.Id,
        Version = options.Version ?? selected.Version,
        Name = options.Name ?? selected.Name,
        PackageFile = rendered,
      };
      await ModpackExport.WriteAsync(
          fs, workspace, finalPlan, output, cancellationToken, reporter);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Writing modpack was cancelled.", ex);
    }
    catch (FormatException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }
}
