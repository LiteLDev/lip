namespace Lip.Sdk.Mcmod.Install;

/// Which package owns each file of the workspace while an operation is applied
/// (protocol/lip-workspace.7.scd, "Installing and uninstalling"): the files of the installed packages,
/// less those of the packages uninstalled so far, and the files written so far. Each path holds a
/// stack of owners in installation order so that overriding a file pushes the overriding package on
/// top and releasing it restores the previous owner. Paths are workspace-relative, '/'-separated
/// and by their long names (McmodInstaller.Owners); they are compared as the paths of the workspace
/// are (WorkspacePaths; the host's rules when null).
internal sealed class FileOwners(WorkspacePaths? paths = null) {
  private readonly Dictionary<string, List<string>> _owners =
      new((paths ?? WorkspacePaths.Host).Comparer);

  /// The identity of the active package owning the file, or null when no package owns it.
  public string? OwnerOf(string path) =>
      _owners.TryGetValue(path, out List<string>? stack) && stack.Count > 0 ? stack[^1] : null;

  /// Records that the package owns the file, unless a package owns it already.
  public void TryAdd(string path, string identity) {
    if (!_owners.TryGetValue(path, out List<string>? stack)) {
      _owners[path] = [identity];
    } else if (stack.Count == 0) {
      stack.Add(identity);
    }
  }

  /// Records that the package is now the active owner of the file (pushing it to the top of the
  /// ownership stack for that path).
  public void Add(string path, string identity) {
    if (!_owners.TryGetValue(path, out List<string>? stack)) {
      _owners[path] = [identity];
      return;
    }

    stack.RemoveAll(o => PackageNames.AreEqual(o, identity));
    stack.Add(identity);
  }

  /// Removes the package from the ownership stack of a single path, restoring any previous owner.
  public void Release(string path, string identity) {
    if (!_owners.TryGetValue(path, out List<string>? stack)) {
      return;
    }

    stack.RemoveAll(o => PackageNames.AreEqual(o, identity));
    if (stack.Count == 0) {
      _owners.Remove(path);
    }
  }

  /// Records that the package owns no file any more, as it has been uninstalled, restoring any
  /// underlying owners.
  public void Release(string identity) {
    foreach (string path in _owners.Keys.ToList()) {
      Release(path, identity);
    }
  }
}
