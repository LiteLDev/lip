using System.IO.Abstractions;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Compat;

namespace Lip.Sdk.PackageFile;

/// Creating package files: lip pkg init (prot/lip-pkg.1.scd, "lip pkg init") and lip pkg migrate
/// (prot/lip-compatibility.7.scd, "lip pkg migrate").
public static class PackageFiles {
  /// The package file that lip pkg init writes for a package id: exactly
  /// { "format": 4, "id": id, "version": "0.1.0", "variants": { "": [ { "side": "server",
  /// "platform": "win-x64" } ] } }.
  public static JsonObject InitDocument(string id) => new() {
    [PackageFormat.FormatKey] = PackageFormat.Format,
    ["id"] = id,
    ["version"] = "0.1.0",
    ["variants"] = new JsonObject {
      [""] = new JsonArray(new JsonObject {
        ["side"] = "server",
        ["platform"] = "win-x64",
      }),
    },
  };

  /// Fails, with a LipException of the code ERR_PKG_INVALID_ARGUMENT, when lip pkg init cannot write lip.toml in directory
  /// because a file or a directory of that name exists there.
  public static void CheckInit(IFileSystem fs, string directory) {
    string name = PackageFormat.FileName;
    string path = fs.Path.Join(directory, name);
    if (fs.Directory.Exists(path)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"A directory named {name} exists in {directory}, so lip pkg init cannot write {name} "
          + $"there. Move or rename that directory and run 'lip pkg init' again.");
    }

    if (fs.File.Exists(path)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"{name} already exists in {directory}, and lip pkg init does not replace it. To edit "
          + $"the package, change {name} by hand; to start over, delete {name} and run 'lip pkg "
          + "init' again.");
    }
  }

  /// Writes the lip.toml of lip pkg init (InitDocument) in directory for a package id, which the
  /// caller has checked to be one (prot/lip-package.7.scd, "Package ids"). Fails as CheckInit
  /// does, and with IOException when lip.toml is created meanwhile: lip.toml is never replaced.
  public static async Task InitAsync(
      IFileSystem fs, string directory, string id, CancellationToken cancellationToken = default) {
    CheckInit(fs, directory);
    await WriteInitAsync(fs, directory, id, cancellationToken);
  }

  /// Writes the lip.toml of lip pkg init without CheckInit, for a caller that checked before it
  /// asked for the package id: a lip.toml created meanwhile is not replaced.
  internal static async Task WriteInitAsync(
      IFileSystem fs, string directory, string id, CancellationToken cancellationToken = default) {
    // Once lip.toml is created, it is written whole: a cancelled init leaves no partial file.
    cancellationToken.ThrowIfCancellationRequested();
    string name = PackageFormat.FileName;
    string path = fs.Path.Join(directory, name);
    RunTrace.Write("init", $"writing {name} in {directory} for {id}");
    Stream stream;
    try {
      stream = fs.File.Open(path, FileMode.CreateNew);
    }
    catch (IOException ex) when (fs.File.Exists(path) || fs.Directory.Exists(path)) {
      throw new IOException(
          $"{name} was created in {directory} by another program while lip was asking, and lip "
          + $"pkg init does not replace it. Delete {name} and run 'lip pkg init' again to start "
          + "over.", ex);
    }

    await using (stream) {
      await stream.WriteAsync(
          Encoding.UTF8.GetBytes(TomlJson.Serialize(InitDocument(id))), CancellationToken.None);
    }
  }

  /// Migrates the tooth.json of format 1, 2 or 3 in directory to a lip.toml, then deletes the
  /// tooth.json (prot/lip-compatibility.7.scd, "lip pkg migrate"), asking ui for what the
  /// tooth.json does not tell. A dependency on github.com/LiteLDev/bds[#v] is written as one on
  /// github.com/LiteLDev/minecraft[#v] (prot/lip-package.7.scd, "Dependency kinds"). Returns the
  /// notes of what was dropped or converted with another meaning, in English. cancellationToken is
  /// honoured before the migration starts; once it has, it runs to its end.
  public static Task<IReadOnlyList<string>> MigrateAsync(
      IFileSystem fs,
      string directory,
      IUserInteraction ui,
      CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return RepositoryMigrator.Migrate(fs, directory, ui);
  }
}
