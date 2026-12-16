using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.ModOrder;

namespace Lip.Sdk.Tests.ModOrder;

/// The load order of the mods of an instance (prot/lip-modorder.5.scd), against the shared
/// fixtures of conformance/modorder/cases.json.
public class ModLoadOrderTests {
  private static readonly string _root =
      OperatingSystem.IsWindows() ? @"C:\instance" : "/instance";

  private static MockFileSystem Instance(IEnumerable<string> directories, string? state) {
    MockFileSystem fs = new();
    fs.AddDirectory(fs.Path.Join(_root, "mods"));
    foreach (string directory in directories) {
      fs.AddDirectory(fs.Path.Join(_root, "mods", directory));
    }

    if (state is not null) {
      fs.AddFile(fs.Path.Join(_root, ".lip", "state.json"), new MockFileData(state));
    }

    return fs;
  }

  /// Whether directories cannot all exist in the mock file system, whose names are compared
  /// ignoring case on Windows: the instance is then read through the pure functions.
  private static bool CollideHere(IReadOnlyList<string> directories) =>
      OperatingSystem.IsWindows()
      && directories.Distinct(StringComparer.OrdinalIgnoreCase).Count() != directories.Count;

  private static List<string> Strings(JsonElement array) =>
      [.. array.EnumerateArray().Select(e => e.GetString()!)];

  [Fact]
  public async Task Conformance_Writing() {
    using JsonDocument fixture = Conformance.Json("modorder", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      JsonElement state = c.GetProperty("state");
      List<string> directories = Strings(c.GetProperty("directories"));
      string? stateText = state.ValueKind == JsonValueKind.Null ? null : state.GetRawText();
      List<string>? preferred = c.TryGetProperty("preferred", out JsonElement p) ? Strings(p) : null;
      IReadOnlyList<string>? order;
      if (CollideHere(directories)) {
        MockFileSystem stateOnly = Instance([], stateText);
        LockFile? lockFile = stateText is null ? null : await new LockStore(stateOnly).Load(_root);
        order = ModLoadOrder.Order(directories, lockFile, preferred);
      } else {
        order = await ModLoadOrder.ComputeAsync(
            Instance(directories, stateText), _root, preferred,
            TestContext.Current.CancellationToken);
      }
      List<string> expected = Strings(c.GetProperty("order"));
      if (order is null || !order.SequenceEqual(expected)) {
        failures.Add($"{c.GetProperty("description").GetString()}: got "
            + $"[{string.Join(", ", order ?? [])}], want [{string.Join(", ", expected)}]");
      }
    }

    Conformance.AssertNone(failures, count, 1);
  }

  [Fact]
  public async Task Conformance_Reading() {
    using JsonDocument fixture = Conformance.Json("modorder", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("reading").EnumerateArray()) {
      count++;
      List<string> directories = Strings(c.GetProperty("directories"));
      string? file = Conformance.StringOrNull(c, "file");
      List<string> expected = Strings(c.GetProperty("load"));
      IReadOnlyList<string> pure = ModLoadOrder.LoadOrder(directories, file);
      if (CollideHere(directories)) {
        if (!pure.SequenceEqual(expected)) {
          failures.Add($"{c.GetProperty("description").GetString()}: got "
              + $"[{string.Join(", ", pure)}], want [{string.Join(", ", expected)}]");
        }

        continue;
      }

      MockFileSystem fs = Instance(directories, null);
      if (file is not null) {
        fs.AddFile(fs.Path.Join(_root, "mods", ModLoadOrder.FileName), new MockFileData(file));
      }

      IReadOnlyList<string>? loaded = await ModLoadOrder.LoadAsync(
          fs, _root, TestContext.Current.CancellationToken);
      if (!pure.SequenceEqual(expected) || loaded is null || !loaded.SequenceEqual(expected)) {
        failures.Add($"{c.GetProperty("description").GetString()}: got "
            + $"[{string.Join(", ", pure)}] / [{string.Join(", ", loaded ?? [])}], want"
            + $" [{string.Join(", ", expected)}]");
      }
    }

    Conformance.AssertNone(failures, count, 1);
  }

  [Fact]
  public void Conformance_Legacy() {
    using JsonDocument fixture = Conformance.Json("modorder", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("legacy").EnumerateArray()) {
      count++;
      Dictionary<string, string> files = c.GetProperty("files").EnumerateObject()
          .ToDictionary(p => p.Name, p => p.Value.GetString()!);
      MockFileSystem fs = new();
      string modsDir = fs.Path.Join(_root, "mods");
      fs.AddDirectory(modsDir);
      foreach ((string name, string text) in files) {
        fs.AddFile(fs.Path.Join(modsDir, name), new MockFileData(text));
      }

      List<string> expected = Strings(c.GetProperty("preferred"));
      IReadOnlyList<string> pure = ModLoadOrder.LegacyPreferred(files);
      IReadOnlyList<string> read = ModLoadOrder.LegacyPreferred(fs, modsDir);
      if (!pure.SequenceEqual(expected) || !read.SequenceEqual(expected)) {
        failures.Add($"{c.GetProperty("description").GetString()}: got "
            + $"[{string.Join(", ", pure)}] / [{string.Join(", ", read)}], want"
            + $" [{string.Join(", ", expected)}]");
      }
    }

    Conformance.AssertNone(failures, count, 1);
  }

  [Fact]
  public async Task WriteAsync_WritesTheOrder_AndLeavesAnUnchangedFileAlone() {
    // Arrange
    MockFileSystem fs = Instance(["b", "A", ".hidden"], null);
    string path = fs.Path.Join(_root, "mods", ModLoadOrder.FileName);
    CancellationToken token = TestContext.Current.CancellationToken;

    // Act
    await ModLoadOrder.WriteAsync(fs, _root, ["b"], token);
    DateTime written = fs.File.GetLastWriteTimeUtc(path);
    fs.File.SetLastWriteTimeUtc(path, written.AddDays(-1));
    await ModLoadOrder.WriteAsync(fs, _root, ["b"], token);

    // Assert
    Assert.Equal(
        "{\n  \"format_version\": 1,\n  \"order\": [\n    \"b\",\n    \"A\"\n  ]\n}\n",
        fs.File.ReadAllText(path).Replace("\r\n", "\n"));
    Assert.Equal(written.AddDays(-1), fs.File.GetLastWriteTimeUtc(path));
    Assert.False(fs.File.Exists(path + ".tmp"));
    Assert.Equal(["b", "A"], await ModLoadOrder.LoadAsync(fs, _root, token));
  }

  [Fact]
  public async Task WithoutModsDirectory_NothingIsComputedOrWritten() {
    MockFileSystem fs = new();
    fs.AddDirectory(_root);
    CancellationToken token = TestContext.Current.CancellationToken;

    Assert.Null(await ModLoadOrder.ComputeAsync(fs, _root, null, token));
    await ModLoadOrder.WriteAsync(fs, _root, null, token);
    Assert.Null(await ModLoadOrder.LoadAsync(fs, _root, token));
    Assert.False(fs.Directory.Exists(fs.Path.Join(_root, "mods")));
  }

  /// A package of mods/name/ whose entry has the deps given as JSON members.
  private static LockedPackage Mod(string id, string name, string deps) => new() {
    Manifest = JsonDocument.Parse($$"""
        { "format": 4, "id": "{{id}}", "version": "1.0.0",
          "variants": { "": [ { "side": "server", "platform": "win-x64", "deps": { {{deps}} } } ] } }
        """).RootElement.Clone(),
    Variant = "",
    Explicit = true,
    Source = id + "@1.0.0",
    Files = [$"mods/{name}/{name}.dll"],
  };

  [Fact]
  public void Order_FakeDependencies_AreIgnored() {
    // "@library" and unknown keys that start with '@' change nothing that a package depends on
    // (prot/lip-package.7.scd, "Dependency kinds").
    LockFile state = new() {
      Side = "server",
      Platform = "win-x64",
      Packages = [
        Mod("example.com/a", "a", "\"example.com/b\": \"*\", \"@library\": \"*\", \"@future\": \"x\""),
        Mod("example.com/b", "b", "\"@library\": \"*\""),
      ],
    };

    Assert.Equal(["b", "a"], ModLoadOrder.Order(["a", "b"], state, null));
  }
}
