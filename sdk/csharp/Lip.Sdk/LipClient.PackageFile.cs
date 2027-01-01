using System.IO.Abstractions;
using System.Text.Json;
using Lip.Sdk.Internal.Ids;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk;

/// The package file and the state file (protocol/lip.toml.5.scd; protocol/state.json.5.scd).
public sealed partial class LipClient {
  /// The state file path relative to a workspace: .lip/state.json.
  public const string StateFileName = ".lip/state.json";

  /// The journal file path relative to a workspace: .lip/journal.
  public const string JournalFileName = ".lip/journal";

  /// The workspace lock file path relative to a workspace: .lip/lock.
  public const string LockFileName = ".lip/lock";

  /// Parses a lip.toml document with its templates rendered (protocol/lip.toml.5.scd).
  public static PackageFile ParsePackageFile(byte[] text) {
    ArgumentNullException.ThrowIfNull(text);
    using JsonDocument doc = PackageFileParser.ParseToml(text);
    PackageFileDocument parsed = PackageFileParser.Parse(doc.RootElement);
    return PublicDocuments.PackageFile(parsed);
  }

  /// Reads the state file of workspace (protocol/state.json.5.scd); null when none exists.
  public static StateFile? ReadState(string workspace) {
    ArgumentNullException.ThrowIfNull(workspace);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(workspace);
    LockFile? lockFile = new LockStore(fs).LoadSynchronously(workspace);
    return lockFile is null ? null : PublicDocuments.State(lockFile);
  }

  /// Initializes lip.toml in directory (protocol/lip-pkg.1.scd, "lip pkg init").
  public static async Task<PackageFile> InitPackageAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(options);
    if (!PackageIds.IsValid(options.Id)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{options.Id}' is not a valid package id.");
    }

    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      await PackageFiles.InitAsync(fs, directory, options.Id, cancellationToken);
      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return ParsePackageFile(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package init was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  /// Migrates tooth.json in directory to lip.toml (protocol/lip-compatibility.7.scd, "lip pkg
  /// migrate").
  public static async Task<PackageFile> MigratePackageAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(answer);
    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      IReadOnlyList<string> notes = await PackageFiles.MigrateAsync(
          fs, directory, new AskerInteraction(answer), cancellationToken);
      foreach (string note in notes) {
        answer.Note(note);
      }

      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return ParsePackageFile(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package migration was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  private sealed class AskerInteraction(IAsker asker) : IUserInteraction {
    public Task PrintInfo(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintSuccess(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintWarning(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintError(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
        action(new Progress<double>());

    public Task ReportProgress(Progress progress, string message) => Task.CompletedTask;

    public Task<string> Ask(string question) {
      string? answer = asker.AskValid(question, _ => null);
      return answer is null
          ? throw new CannotAskException($"Needs {question}, but no answer was provided.")
          : Task.FromResult(answer);
    }
  }
}
