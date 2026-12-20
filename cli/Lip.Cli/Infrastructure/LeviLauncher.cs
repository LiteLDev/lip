using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lip.Cli.Infrastructure;

/// LeviLauncher, the launcher of the client, to which lip hands the links of the client
/// (protocol/lip-uri.7.scd, "Opening a link of the client").
public static class LeviLauncher {
  /// Where the user gets LeviLauncher.
  public const string DownloadUrl = "https://levimc.org/LeviLauncher/";

  /// The executable of LeviLauncher: the first one on PATH, then the first of the places that
  /// its installers use; null when there is none. The environment is given for tests.
  public static string? Find(
      Func<string, string?> environment, bool windows, bool macOS, Func<string, bool> fileExists) {
    string name = windows ? "LeviLauncher.exe" : "LeviLauncher";
    char separator = windows ? ';' : ':';
    foreach (string directory in (environment("PATH") ?? "").Split(separator)) {
      if (directory == "") {
        continue;
      }

      string candidate;
      try {
        candidate = Path.Join(directory, name);
      }
      catch (ArgumentException) {
        continue;
      }

      if (fileExists(candidate)) {
        return candidate;
      }
    }

    List<string> known = [];
    if (windows) {
      if (environment("LOCALAPPDATA") is { Length: > 0 } local) {
        known.Add(Path.Join(local, "Programs", "LeviLauncher", name));
      }

      if (environment("ProgramFiles") is { Length: > 0 } programFiles) {
        known.Add(Path.Join(programFiles, "LeviLauncher", name));
      }
    } else if (macOS) {
      const string bundle = "LeviLauncher.app/Contents/MacOS/LeviLauncher";
      known.Add("/Applications/" + bundle);
      if (environment("HOME") is { Length: > 0 } home) {
        known.Add(Path.Join(home, "Applications", bundle));
      }
    }

    return known.FirstOrDefault(fileExists);
  }

  /// The executable of LeviLauncher on this system, or null.
  public static string? Find() =>
      Find(
          Environment.GetEnvironmentVariable,
          OperatingSystem.IsWindows(),
          OperatingSystem.IsMacOS(),
          File.Exists);

  /// Starts LeviLauncher with --uri and the link, without waiting for it; false when it cannot
  /// be started.
  public static bool OpenLink(string executable, string link) {
    ProcessStartInfo start = new(executable) { UseShellExecute = false };
    start.ArgumentList.Add("--uri");
    start.ArgumentList.Add(link);
    try {
      using Process? process = Process.Start(start);
      return process is not null;
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException
        or InvalidOperationException) {
      return false;
    }
  }
}
