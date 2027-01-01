namespace Lip.Sdk.Internal.Mcmod.Install;

/// Which package owns each file of the workspace while an operation is applied
/// (protocol/lip-workspace.7.scd, "Installing and uninstalling"): the files of the installed packages,
/// less those of the packages uninstalled so far, and the files written so far. Each path holds a
/// stack of owners in installation order so that overriding a file pushes the overriding package on
/// top and releasing it restores the previous owner. Paths are workspace-relative, '/'-separated
/// and by their long names (McmodInstaller.Owners); they are compared as the paths of the workspace
/// are (WorkspacePaths; the host's rules when null).
internal sealed class FileOwners {
  private readonly StringComparer _comparer;
  private readonly Dictionary<string, List<string>> _owners;

  /// The paths on whose stack each package is, by folded identity.
  private readonly Dictionary<string, HashSet<string>> _files = new(StringComparer.Ordinal);

  public FileOwners(WorkspacePaths? paths = null) {
    _comparer = (paths ?? WorkspacePaths.Host).Comparer;
    _owners = new(_comparer);
  }

  /// The identity of the active package owning the file, or null when no package owns it.
  public string? OwnerOf(string path) =>
      _owners.TryGetValue(path, out List<string>? stack) && stack.Count > 0 ? stack[^1] : null;

  /// The identity of the topmost package other than identity owning the file, or null.
  public string? OtherOwnerOf(string path, string identity) {
    if (_owners.TryGetValue(path, out List<string>? stack)) {
      for (int i = stack.Count - 1; i >= 0; i--) {
        if (!PackageNames.AreEqual(stack[i], identity)) {
          return stack[i];
        }
      }
    }

    return null;
  }

  /// Records that the package owns the file, unless a package owns it already.
  public void TryAdd(string path, string identity) {
    if (!_owners.ContainsKey(path)) {
      Add(path, identity);
    }
  }

  /// Records that the package is now the active owner of the file (pushing it to the top of the
  /// ownership stack for that path).
  public void Add(string path, string identity) {
    if (!_owners.TryGetValue(path, out List<string>? stack)) {
      stack = new(1);
      _owners[path] = stack;
    } else {
      Remove(stack, identity);
    }

    stack.Add(identity);
    string key = PackageNames.Fold(identity);
    if (!_files.TryGetValue(key, out HashSet<string>? files)) {
      files = new(_comparer);
      _files[key] = files;
    }

    files.Add(path);
  }

  /// Removes the package from the ownership stack of a single path, restoring any previous owner.
  public void Release(string path, string identity) {
    Drop(path, identity);
    _files.GetValueOrDefault(PackageNames.Fold(identity))?.Remove(path);
  }

  /// Records that the package owns no file any more, as it has been uninstalled, restoring any
  /// underlying owners.
  public void Release(string identity) {
    if (_files.Remove(PackageNames.Fold(identity), out HashSet<string>? files)) {
      foreach (string path in files) {
        Drop(path, identity);
      }
    }
  }

  private void Drop(string path, string identity) {
    if (!_owners.TryGetValue(path, out List<string>? stack)) {
      return;
    }

    Remove(stack, identity);
    if (stack.Count == 0) {
      _owners.Remove(path);
    }
  }

  private static void Remove(List<string> stack, string identity) {
    for (int i = stack.Count - 1; i >= 0; i--) {
      if (PackageNames.AreEqual(stack[i], identity)) {
        stack.RemoveAt(i);
      }
    }
  }
}
