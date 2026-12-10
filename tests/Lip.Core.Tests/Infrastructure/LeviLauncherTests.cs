using Lip.Core.Infrastructure;

namespace Lip.Core.Tests.Infrastructure;

/// Where lip finds LeviLauncher (protocol/lip-uri.md, "Opening a link of the client").
public class LeviLauncherTests {
  private static Func<string, string?> Env(Dictionary<string, string> values) =>
      name => values.GetValueOrDefault(name);

  [Fact]
  public void Find_OnPath_TakesTheFirst() {
    HashSet<string> files = [Path.Join("/b", "LeviLauncher"), Path.Join("/c", "LeviLauncher")];

    string? found = LeviLauncher.Find(
        Env(new() { ["PATH"] = "/a::/b:/c" }), windows: false, macOS: false, files.Contains);

    Assert.Equal(Path.Join("/b", "LeviLauncher"), found);
  }

  [Fact]
  public void Find_OnWindows_LooksForTheExeThenTheInstallDirectories() {
    string local = Path.Join("L", "Programs", "LeviLauncher", "LeviLauncher.exe");
    string program = Path.Join("P", "LeviLauncher", "LeviLauncher.exe");
    Dictionary<string, string> env = new() { ["PATH"] = "x;y", ["LOCALAPPDATA"] = "L", ["ProgramFiles"] = "P" };

    Assert.Equal(local, LeviLauncher.Find(Env(env), true, false, f => f == local || f == program));
    Assert.Equal(program, LeviLauncher.Find(Env(env), true, false, f => f == program));
    Assert.Equal(
        Path.Join("y", "LeviLauncher.exe"),
        LeviLauncher.Find(Env(env), true, false, f => f == Path.Join("y", "LeviLauncher.exe") || f == local));
  }

  [Fact]
  public void Find_OnMacOS_LooksInTheApplications() {
    const string system = "/Applications/LeviLauncher.app/Contents/MacOS/LeviLauncher";
    string user = Path.Join("/home/u", "Applications", "LeviLauncher.app/Contents/MacOS/LeviLauncher");
    Dictionary<string, string> env = new() { ["HOME"] = "/home/u" };

    Assert.Equal(system, LeviLauncher.Find(Env(env), false, true, f => f == system || f == user));
    Assert.Equal(user, LeviLauncher.Find(Env(env), false, true, f => f == user));
  }

  [Fact]
  public void Find_Nowhere_IsNull() {
    Assert.Null(LeviLauncher.Find(Env(new() { ["PATH"] = "/a" }), false, false, _ => true is false));
  }
}
