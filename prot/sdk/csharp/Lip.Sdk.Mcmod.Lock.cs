// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Mcmod.Lock.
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

using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using System.IO.Abstractions;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lip.Sdk.Mcmod.Lock;

/// <summary>
/// Reads and writes the state file (prot/state.json.5.scd, state.schema.json), called the
/// lock in the code. It is a JSON file (prot/lip-protocol.7.scd), read and written through JsonFile.
///
/// The state file lives inside the workspace, in &lt;root&gt;/.lip/state.json, so that it
/// follows the workspace when the workspace is moved, renamed or copied. Next to it in .lip are
/// the workspace lock (WorkspaceMutex) and the journal (WorkspaceTransaction). A workspace without
/// the state file has no installed packages, unless it has a tooth_lock.json
/// (ToothLockMigration), which the first state file written replaces (CommitStaged).
/// </summary>
public partial class LockStore(IFileSystem fs) {
  /// <summary>
  /// The directory of lip's own files in the workspace root, and the files in it.
  /// </summary>
  public const string LipDirectory = ".lip";

  public const string FileName = "state.json";

  public const string StagedFileName = "state.json.tmp";

  public const string MutexFileName = "lock";

  public const string ServerLockFileName = "server.lock";

  public const string JournalFileName = "journal";

  public const string OverridesDirectory = "overrides";

  /// <summary>
  /// Returns null when none exists. Throws LockFormatException when the lock exists but cannot
  /// be read. A state file of linux-x64 is read as LinuxWorkspace reads it, which throws a
  /// LipException of the code ERR_PKG_INVALID_STATE when it cannot.
  /// </summary>
  public Task<LockFile?> Load(string workspaceRoot) => throw null!;
}

/// <summary>
/// The server lock (prot/lip-workspace.7.scd, "Server lock"), held by the process that runs the
/// server of a workspace for as long as lip run runs it, so that at most one server of the
/// workspace runs. It is the file &lt;root&gt;/.lip/server.lock, opened without sharing, as the
/// workspace lock is (WorkspaceMutex).
/// </summary>
public sealed class ServerLock : IDisposable {
  // No public constructor.
  internal ServerLock() => throw null!;

  /// <summary>
  /// Whether a process, this one included, holds the server lock of a workspace: whether its
  /// server runs. Takes no lock and creates no file; the lock file is open for a moment only,
  /// which Acquire waits out. False when that cannot be told, such as without a lock file.
  /// </summary>
  public static bool IsHeld(IFileSystem fs, string workspaceRoot) => throw null!;

  public void Dispose() => throw null!;
}

/// <summary>
/// Thrown when another process is changing the same workspace.
/// </summary>
public class WorkspaceBusyException : InvalidOperationException {
  // No public constructor.
  internal WorkspaceBusyException() => throw null!;
}
