using System.Text.Json;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Internal.Storage;

/// The public form of package files and state files, and back.
internal static class PublicDocuments {
  public static PackageFile PackageFile(PackageFileDocument doc) {
    JsonElement root = doc.Json;
    Info? info = null;
    if (root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("info", out JsonElement infoEl)
        && infoEl.ValueKind == JsonValueKind.Object) {
      string? name = infoEl.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String
          ? n.GetString()
          : null;
      string? desc = infoEl.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String
          ? d.GetString()
          : null;
      string? logo = infoEl.TryGetProperty("logo", out JsonElement l) && l.ValueKind == JsonValueKind.String
          ? l.GetString()
          : null;
      List<string> tags = [];
      if (infoEl.TryGetProperty("tags", out JsonElement t) && t.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement tag in t.EnumerateArray()) {
          if (tag.ValueKind == JsonValueKind.String) {
            tags.Add(tag.GetString()!);
          }
        }
      }

      info = new Info(name, desc, tags, logo);
    }

    List<VariantEntries> variants = [];
    foreach ((string variantName, IReadOnlyList<PackageEntry> entries) in doc.Variants) {
      List<Entry> mappedEntries = [];
      foreach (PackageEntry e in entries) {
        List<Dependency> deps = [];
        if (e.Json.ValueKind == JsonValueKind.Object
            && e.Json.TryGetProperty("deps", out JsonElement depsEl)
            && depsEl.ValueKind == JsonValueKind.Object) {
          foreach (JsonProperty prop in depsEl.EnumerateObject()) {
            if (prop.Value.ValueKind == JsonValueKind.String) {
              deps.Add(new Dependency(prop.Name, prop.Value.GetString()!));
            }
          }
        }

        List<Asset> assets = [
          .. e.Assets.Select(a => new Asset(
              a.Type.ToToml(),
              a.Urls,
              a.Src,
              [.. a.Placements.Select(p => new Place(p.Src, p.Dest))])),
        ];
        List<string> preserve = [.. e.PreserveFiles.Select(g => g.Pattern)];
        List<string> purge = [.. e.RemoveFiles.Select(g => g.Pattern)];
        Hooks hooks = new(
            e.Hooks.PreInstall, e.Hooks.PostInstall, e.Hooks.PreUninstall, e.Hooks.PostUninstall);
        mappedEntries.Add(new Entry(
            e.Side.ToSpecString(), e.Platform, deps, e.Modpack, assets, preserve, purge, hooks));
      }

      variants.Add(new VariantEntries(variantName, mappedEntries));
    }

    return new PackageFile(
        PackageFormat.Format, doc.Id, doc.Version.ToString(), info, variants, root.Clone());
  }

  public static StateFile State(LockFile lockFile) {
    LockFile disk = LockStore.ToFile(lockFile);
    StateGame? game = disk.Game is { } g ? new StateGame(g.Build, g.BuildHint) : null;
    List<StatePackage> packages = [];
    foreach (LockedPackage p in disk.Packages) {
      PackageFile manifest = PackageFile(PackageFileParser.Parse(p.Manifest));
      List<OverriddenFile> overrides = p.Overrides is null
          ? []
          : [.. p.Overrides.Select(o => new OverriddenFile(o.Path, o.Owner, o.Backup, o.Executable))];
      IReadOnlyDictionary<string, JsonElement>? assetData = p.AssetData is { Count: > 0 }
          ? p.AssetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
          : null;
      packages.Add(new StatePackage(
          manifest, p.Variant, p.Explicit, p.Ref, p.Commit, p.Files, p.HooksConfirmed, overrides,
          assetData));
    }

    return new StateFile(disk.Format, disk.Side, disk.Platform, game, packages);
  }

  public static LockFile LockFile(StateFile state) {
    LockedGame? game = state.Game is { } g
        ? new LockedGame { Build = g.Build, BuildHint = g.BuildHint }
        : null;
    List<LockedPackage> packages = [
      .. state.Packages.Select(p => new LockedPackage {
        Manifest = p.Manifest.RawJson,
        Variant = p.Variant,
        Explicit = p.Explicit,
        Ref = p.Ref,
        Commit = p.Commit,
        Files = [.. p.Files],
        AssetData = p.AssetData is { Count: > 0 }
            ? p.AssetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
            : null,
        HooksConfirmed = p.HooksConfirmed,
        Overrides = p.Overrides.Count == 0
            ? null
            : [.. p.Overrides.Select(o => new FileOverride {
              Path = o.Path,
              Owner = o.Owner,
              Backup = o.Backup,
              Executable = o.Executable,
            })],
      }),
    ];
    LockFile file = new() {
      Format = state.Format,
      Side = state.Side,
      Platform = state.Platform,
      Game = game,
      Packages = packages,
    };
    return LockStore.FromFile(file);
  }
}
