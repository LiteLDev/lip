using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Core.Infrastructure;
using Lip.Core.Json;
using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Install;
using Lip.Core.Mcmod.Lock;
using Moq;

namespace Lip.Core.Tests.Mcmod;

/// End-to-end tests of install, uninstall, update and list (protocol/lip-install.md,
/// protocol/lip-uninstall.md, protocol/lip-update.md, protocol/lip-list.md,
/// protocol/lip-workspace.md, protocol/state.json.md) through the whole pipeline of
/// WorkspaceHarness.
public class McmodServiceTests {
  private const string Lib = "example.com/lib";
  private const string App = "example.com/app";

  private static readonly OperationOptions _options = new();

  private readonly WorkspaceHarness _ws = new();

  #region Install

  [Fact]
  public async Task Install_RemoteRepository_RecordsWorkspaceFile() {
    // Arrange
    string commit = _ws.Git.AddTag(Lib, "v1.0.0", new() {
      ["lip.toml"] = LibPackageFile("1.0.0"),
      ["lib.dll"] = "lib 1.0.0",
    });

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(4, lockFile.Format);
    Assert.Equal("server", lockFile.Side);
    Assert.Equal(WorkspaceHarness.Platform, lockFile.Platform);
    LockedPackage package = Assert.Single(lockFile.Packages);
    Assert.Equal((Lib, "", "1.0.0", true, Lib), (
        package.Id, package.Variant, package.Version, package.Explicit, package.Source));
    Assert.Equal(commit, package.Commit);
    Assert.Equal(["lib/lib.dll"], package.Files);
    Assert.True(JsonNode.DeepEquals(
        Toml(LibPackageFile("1.0.0")), JsonNode.Parse(package.Manifest.GetRawText())));
  }

  [Fact]
  public async Task Install_WithoutPlatform_UsesWinX64WhateverTheSystem() {
    // Arrange: without a state file, the platform is win-x64 on every system
    // (protocol/lip.md, "Environment").
    AddLib("1.0.0");

    // Act
    await _ws.Service.Install([Lib], new OperationOptions());

    // Assert
    Assert.Equal("win-x64", (await _ws.Lock()).Platform);
    Assert.True(_ws.Exists("lib/lib.dll"));
  }

  [Fact]
  public async Task Install_RemoteRepository_WritesTheMembersOfTheSchema() {
    // Arrange
    AddLib("1.0.0");
    _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "x",
    });

    // Act
    await _ws.Service.Install([Lib, "x.zip"], _options);

    // Assert: "commit" only for a package from a remote repository.
    using JsonDocument document = JsonFile.Parse(_ws.Fs.File.ReadAllBytes(_ws.LockPath));
    JsonElement[] packages = [.. document.RootElement.GetProperty("packages").EnumerateArray()];
    Assert.Equal(
        ["manifest", "variant", "explicit", "ref", "commit", "files"],
        packages[0].EnumerateObject().Select(p => p.Name));
    Assert.Equal(
        ["manifest", "variant", "explicit", "ref", "files"],
        packages[1].EnumerateObject().Select(p => p.Name));
  }

  [Fact]
  public async Task Install_LocalZip_RecordsFileUriSourceAndNoCommit() {
    // Arrange: a self asset placing through plugins/, and a zip asset.
    byte[] extra = WorkspaceHarness.Zip(new() { ["y.txt"] = "y" });
    _ws.AddDownload("https://example.com/extra.zip", extra);
    string packageFile = WorkspaceHarness.LipToml("example.com/pkg", "1.0.0", """
        "assets": [
          { "type": "self", "place": [ { "src": "x.txt", "dest": "mods/pkg/x.txt" } ] },
          {
            "type": "zip",
            "urls": [ "https://example.com/extra.zip" ],
            "place": [ { "src": "y.txt", "dest": "extra/y.txt" } ]
          }
        ]
        """);
    string path = _ws.AddZip("pkg.zip", new() { ["lip.toml"] = packageFile, ["x.txt"] = "x" });

    // Act
    await _ws.Service.Install(["pkg.zip"], _options);

    // Assert
    Assert.Equal("x", _ws.Fs.File.ReadAllText(_ws.Path("mods/pkg/x.txt")));
    Assert.Equal("y", _ws.Fs.File.ReadAllText(_ws.Path("extra/y.txt")));
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    string uri = Ref.FromFile(path).ToString();
    Assert.StartsWith("file:", uri);
    Assert.Equal(uri, package.Source);
    Assert.Null(package.Commit);
    Assert.Equal(["mods/pkg/x.txt", "extra/y.txt"], package.Files);
    Assert.True(JsonNode.DeepEquals(
        Toml(packageFile), JsonNode.Parse(package.Manifest.GetRawText())));
  }

  [Fact]
  public async Task Install_NewestVersion_OpensOnlyTheNewestTag() {
    // Arrange
    for (int i = 0; i < 20; i++) {
      AddLib($"1.{i}.0");
    }

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Equal("lib 1.19.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
    Assert.Single(_ws.Git.ListedTrees.Distinct());
  }

  [Fact]
  public async Task Install_WithDependency_InstallsDependencyPackage() {
    // Arrange
    AddLibAndApp();

    // Act
    await _ws.Service.Install([$"{App}@1.0.0"], _options);

    // Assert: in installation order, the dependency first.
    Assert.Equal(
        [(Lib, "1.1.0", false), (App, "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal([Lib, $"{App}@1.0.0"], lockFile.Packages.Select(p => p.Source));
    Assert.True(_ws.Exists("lib/lib.dll"));
    Assert.True(_ws.Exists("app/app.dll"));
  }

  [Fact]
  public async Task Install_FormatThreeDependency_InstallsBoth() {
    // Arrange: app of format 4 depends on lib of format 3.
    _ws.AddTag(Lib, "1.0.0", new() {
      ["tooth.json"] = WorkspaceHarness.Tooth(Lib, "1.0.0", "lib/lib.dll"),
      ["file.dll"] = "lib 1.0.0",
    });
    AddApp("1.0.0", ">=1.0.0");

    // Act
    await _ws.Service.Install([App], _options);

    // Assert
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        [(Lib, false), (App, true)], lockFile.Packages.Select(p => (p.Id, p.Explicit)));
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));

    // The tooth.json is recorded as the package file derived from it.
    Assert.True(JsonNode.DeepEquals(
        JsonNode.Parse($$"""
            {
              "format": 4,
              "id": "{{Lib}}",
              "version": "1.0.0",
              "variants": {
                "": [ {
                  "side": "server",
                  "platform": "{{WorkspaceHarness.Platform}}",
                  "assets": [
                    { "type": "self", "place": [ { "src": "file.dll", "dest": "lib/lib.dll" } ] }
                  ]
                } ]
              }
            }
            """),
        JsonNode.Parse(lockFile.Packages[0].Manifest.GetRawText())));
  }

  [Fact]
  public async Task Install_FormatThreeWithOtherVersionThanItsTag_RecordsTheTagVersion() {
    // Arrange
    _ws.AddTag(Lib, "1.2.0", new() {
      ["tooth.json"] = WorkspaceHarness.Tooth(Lib, "0.9.0", "lib/lib.dll"),
      ["file.dll"] = "lib",
    });

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal("1.2.0", package.Version);
    Assert.Equal("1.2.0", package.Manifest.GetProperty("version").GetString());
    Assert.Equal([(Lib, "1.2.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
  }

  [Fact]
  public async Task Install_AlreadyExplicit_Throws() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([Lib], _options);

    // Act & Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Lib], _options));
    Assert.Contains("already explicitly installed", ex.Message);
  }

  [Fact]
  public async Task Install_TwoArgumentsOfOneIdentity_ThrowsWithoutChanges() {
    // Arrange
    AddLibAndApp();

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Lib, $"{Lib}@1.0.0"], _options));
    Assert.False(_ws.Exists("lib/lib.dll"));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  [Fact]
  public async Task Install_DependencyPackage_MarksItExplicit() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([App], _options);

    // Act
    await _ws.Service.Install([$"{Lib}@1.1.0"], _options);

    // Assert: kept as it is, now with the source of the request.
    LockedPackage lib = (await _ws.Lock()).Packages.Single(p => p.Id == Lib);
    Assert.Equal((true, "1.1.0", $"{Lib}@1.1.0"), (lib.Explicit, lib.Version, lib.Source));
  }

  [Fact]
  public async Task Install_DependencyPackageThatFitsTheRequest_KeepsItsVersion() {
    // Arrange: lib 1.0.0 is a dependency package; lib 1.1.0 is newer.
    AddLibAndApp();
    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);
    await _ws.Service.Install([$"{App}@1.0.0"], _options);
    await _ws.Service.Uninstall([Lib], _options);
    _ws.Restart();

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert: it only becomes explicitly installed (protocol/lip-install.md).
    LockedPackage lib = (await _ws.Lock()).Packages.Single(p => p.Id == Lib);
    Assert.Equal((true, "1.0.0", Lib), (lib.Explicit, lib.Version, lib.Source));
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Install_DependencyPackagesChosenAgain_KeepTheInstalledVersionsThatFit() {
    // Arrange: a needs d and e, installed at 1.0.0; b needs e ^2.0.0.
    AddPackage("example.com/d", "1.0.0");
    AddPackage("example.com/e", "1.0.0");
    AddPackage("example.com/a", "1.0.0", "example.com/d", ">=1.0.0", "example.com/e", ">=1.0.0");
    await _ws.Service.Install(["example.com/a"], _options);
    AddPackage("example.com/d", "2.0.0");
    AddPackage("example.com/e", "2.0.0");
    AddPackage("example.com/b", "1.0.0", "example.com/e", "^2.0.0");
    _ws.Restart();

    // Act
    await _ws.Service.Install(["example.com/b"], _options);

    // Assert: only e changes version (protocol/lip-install.md).
    Assert.Equal(
        [("example.com/d", "1.0.0"), ("example.com/e", "2.0.0")],
        (await _ws.Service.List()).Where(p => !p.Explicit).Select(p => (p.Identity, p.Version)));
  }

  [Fact]
  public async Task Install_InstalledDependencyTooOld_ReplacesIt() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);
    await _ws.Service.Install([$"{App}@1.0.0"], _options);
    await _ws.Service.Uninstall([Lib], _options);
    Assert.Equal(
        [(Lib, "1.0.0", false), (App, "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));

    // Act: app 2.0.0 needs lib >=1.1.0, so the installed lib cannot stay.
    await _ws.Service.Update([$"{App}@2.0.0"], _options);

    // Assert
    Assert.Equal(
        [(Lib, "1.1.0", false), (App, "2.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal("lib 1.1.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Install_DryRunOfInstalledDependency_ReportsMarkingIt() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([App], _options);
    List<string> infos = [];
    _ws.Ui.Setup(u => u.PrintInfo(It.IsAny<string>()))
        .Callback((string message) => infos.Add(message))
        .Returns(Task.CompletedTask);

    // Act
    OperationResult plan = await _ws.Service.Install([Lib], _options with { DryRun = true });

    // Assert: protocol/lip-install.md, a dry run reports the packages it would mark as explicitly
    // installed. That is more than another source to record.
    Assert.Contains($"Dry run: would mark {Lib} 1.1.0 as explicitly installed.", infos);
    Assert.Equal(new OperationResult(Changes: true, OnlyStateFile: true), plan);
    Assert.False((await _ws.Lock()).Packages.Single(p => p.Id == Lib).Explicit);
  }

  [Fact]
  public async Task Install_DryRun_NamesEachPackageAndWhyItIsNotTheNewest() {
    // Arrange: app 2.0.0 needs lib >=1.1.0, but lib 1.0.0 is requested.
    AddLibAndApp();
    List<string> infos = [];
    _ws.Ui.Setup(u => u.PrintInfo(It.IsAny<string>()))
        .Callback((string message) => infos.Add(message))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([App, $"{Lib}@1.0.0"], _options with { DryRun = true });

    // Assert: protocol/lip-install.md, the messages name the packages; the files they would
    // write are left to the run trace.
    Assert.Contains(infos, m => m.StartsWith($"Dry run: would install {Lib} 1.0.0 ("));
    Assert.Contains(infos, m => m.StartsWith($"Dry run: would install {App} 1.0.0 ("));
    Assert.Contains(
        $"  {App} 1.0.0 is not the newest version: {App} 2.0.0 needs {Lib} >=1.1.0, but"
            + $" {Lib} 1.0.0 was requested.",
        infos);
    Assert.DoesNotContain(infos, m => m.StartsWith("Would "));
  }

  [Fact]
  public async Task Install_DryRun_ChangesNothing() {
    // Arrange
    AddLibAndApp(hook: true);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    await _ws.Service.Install([App], _options with { DryRun = true });

    // Assert
    Assert.Equal(before, WorkspaceSnapshot());
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path(".lip")));
    _ws.CommandRunner.Verify(
        r => r.Run(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  /// protocol/lip.md, "Dry run": no file is created, replaced or deleted, but the entries of the
  /// cache.
  [Fact]
  public async Task Install_DryRunOfUrl_CachesTheDownloadOnly() {
    // Arrange
    const string url = "https://example.com/pkg.zip";
    _ws.AddDownload(url, WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/pkg", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "x",
    }));
    ClearCache();

    // Act
    await _ws.Service.Install([url], _options with { DryRun = true });

    // Assert
    Assert.Single(CacheSnapshot());
    Assert.False(_ws.Fs.File.Exists(_ws.Path("x.txt")));
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path(".lip")));
  }

  /// protocol/lip.md, "Dry run": the URL is downloaded again (protocol/lip-workspace.md,
  /// "Operations"), into the cache, and nothing else changes.
  [Fact]
  public async Task Update_DryRunOfUrl_DownloadsItAgainIntoTheCacheOnly() {
    // Arrange
    const string url = "https://example.com/pkg.zip";
    _ws.AddDownload(url, WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/pkg", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "1",
    }));
    await _ws.Service.Install([url], _options);
    byte[] newer = WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/pkg", "2.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "2",
    });
    _ws.AddDownload(url, newer);
    _ws.Restart();
    Dictionary<string, string> cacheBefore = CacheSnapshot();

    // Act
    await _ws.Service.Update([url], _options with { DryRun = true });

    // Assert: the new version was read and cached, but the workspace did not change.
    Dictionary<string, string> cacheAfter = CacheSnapshot();
    Assert.Equal(cacheBefore.Keys, cacheAfter.Keys);
    Assert.Equal([Convert.ToHexString(newer)], cacheAfter.Values);
    Assert.Equal("1", _ws.Fs.File.ReadAllText(_ws.Path("x.txt")));
    _ws.Ui.Verify(u => u.PrintInfo(It.Is<string>(m => m.Contains("2.0.0"))), Times.AtLeastOnce);
  }

  /// The files of the cache with their content in hex.
  private Dictionary<string, string> CacheSnapshot() =>
      _ws.Fs.Directory.Exists(LipDirectories.Cache)
          ? _ws.Fs.Directory.GetFiles(LipDirectories.Cache, "*", SearchOption.AllDirectories)
              .ToDictionary(f => f, f => Convert.ToHexString(_ws.Fs.File.ReadAllBytes(f)))
          : [];

  [Fact]
  public async Task Install_VariantsTogether_RecordsVariantIdentities() {
    // Arrange
    AddVariantsPackage();

    // Act
    await _ws.Service.Install([$"{Lib}#a", $"{Lib}#b"], _options);

    // Assert
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        [($"{Lib}#a", "a", $"{Lib}#a"), ($"{Lib}#b", "b", $"{Lib}#b")],
        lockFile.Packages.Select(p => (p.Identity, p.Variant, p.Source)));
    Assert.Equal("a", _ws.Fs.File.ReadAllText(_ws.Path("a.dll")));
    Assert.Equal("b", _ws.Fs.File.ReadAllText(_ws.Path("b.dll")));
  }

  [Fact]
  public async Task Install_BranchRef_RecordsCommitAndUpdateFollowsHead() {
    // Arrange
    string first = _ws.Git.AddBranch(Lib, "main", new() {
      ["lip.toml"] = LibPackageFile("1.2.0"),
      ["lib.dll"] = "head 1",
    });

    // Act
    await _ws.Service.Install([$"{Lib}@branch:main"], _options);
    LockedPackage installed = Assert.Single((await _ws.Lock()).Packages);
    string second = _ws.Git.AddBranch(Lib, "main", new() {
      ["lip.toml"] = LibPackageFile("1.2.0"),
      ["lib.dll"] = "head 2",
    });
    _ws.Restart();
    await _ws.Service.Update([], _options);

    // Assert: the version is the package file's, as a branch has no tag version; the new commit
    // differs, so the package is replaced.
    Assert.Equal(("1.2.0", $"{Lib}@branch:main"), (installed.Version, installed.Source));
    Assert.Equal(first, installed.Commit);
    Assert.Equal("head 2", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
    LockedPackage updated = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(second, updated.Commit);
    Assert.Equal($"{Lib}@branch:main", updated.Source);
  }

  [Fact]
  public async Task Install_TagAndRevRefs_UsePackageFileVersionAndExactCommit() {
    // Arrange
    _ws.Git.AddTag(Lib, "nightly", new() {
      ["lip.toml"] = LibPackageFile("3.0.0-nightly"),
      ["lib.dll"] = "nightly",
    });
    string rev = _ws.Git.AddBranch(App, "dev", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(App, "0.1.0"),
    });
    _ws.Git.AddBranch(App, "dev", new() { ["lip.toml"] = WorkspaceHarness.LipToml(App, "0.2.0") });

    // Act
    await _ws.Service.Install([$"{Lib}@tag:nightly", $"{App}@rev:{rev}"], _options);

    // Assert: the rev stays at the commit the branch has moved away from.
    Assert.Equal(
        [(App, "0.1.0", $"{App}@rev:{rev}"), (Lib, "3.0.0-nightly", $"{Lib}@tag:nightly")],
        (await _ws.Lock()).Packages.Select(p => (p.Id, p.Version, p.Source)).Order());
  }

  [Fact]
  public async Task Install_FormatThreeTagDeclaresOtherVersion_UsesTagVersionQuietly() {
    // Arrange
    _ws.AddTag(Lib, "2.0.0", new() {
      ["tooth.json"] = WorkspaceHarness.Tooth(Lib, "1.9.0", "lib/lib.dll"),
      ["file.dll"] = "lib",
    });

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal("2.0.0", package.Version);
    // A mismatch the package author made is no concern of the user's.
    Assert.Empty(_ws.Warnings);
  }

  [Fact]
  public async Task Install_ClientSideRecorded_ThrowsWithoutChanges() {
    // Arrange
    AddLibAndApp();
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "client", "platform": "win-x64", "packages": [] }
        """);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Lib], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Install_OtherPlatformRecorded_ThrowsWithoutChanges() {
    // Arrange: protocol/lip.md, "Environment": the platform is win-x64; a state file of a
    // platform other than win-x64 and linux-x64 fails the command.
    AddLibAndApp();
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "server", "platform": "osx-arm64", "packages": [] }
        """);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Lib], _options));

    // Assert
    Assert.Contains("osx-arm64", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  /// A state file of linux-x64 written by an earlier lip, with the Linux server installed from
  /// the given source, and the given other packages (JSON objects).
  private void AddLinuxWorkspace(string serverSource = Server, params string[] others) {
    _ws.AddFile("bedrock_server", "elf");
    _ws.AddFile("server.properties", "props");
    _ws.AddFile(".lip/state.json", $$"""
        {
          "format": 4, "side": "server", "platform": "linux-x64",
          "packages": [
            {
              "manifest": {
                "format": 4, "id": "{{Server}}", "version": "1.21.0",
                "variants": { "": [
                  { "side": "server", "platform": "linux-x64",
                    "assets": [ { "type": "zip",
                      "urls": [ "https://www.minecraft.net/bedrockdedicatedserver/bin-linux/bedrock-server-1.21.0.03.zip" ],
                      "place": [ { "src": "", "dest": "" } ] } ],
                    "preserve": [ "server.properties" ],
                    "hooks": { "post_install": [ "chmod +x bedrock_server" ] } }
                ] }
              },
              "variant": "", "explicit": true, "ref": "{{serverSource}}",
              "files": [ "bedrock_server", "server.properties" ]
            }{{string.Concat(others.Select(o => ", " + o))}}
          ]
        }
        """);
  }

  private const string Server = "github.com/LiteLDev/bds";

  [Theory]
  [InlineData(Server, Server + "#linux")]
  [InlineData("github.com/litelDEV/BDS@1.21.0", "github.com/litelDEV/BDS#linux@1.21.0")]
  public async Task List_LinuxWorkspace_ReadsTheServerAsItsVariantLinux(
      string source, string read) {
    // Arrange: protocol/lip-compatibility.md, "Workspaces of linux-x64".
    AddLinuxWorkspace(source);

    // Act
    IReadOnlyList<InstalledPackage> packages = await _ws.Service.List();
    LockFile lockFile = (await _ws.LockStore.Load(_ws.Root))!;

    // Assert
    Assert.Equal($"{Server}#linux", Assert.Single(packages).Identity);
    Assert.Equal("win-x64", lockFile.Platform);
    LockedPackage package = Assert.Single(lockFile.Packages);
    Assert.Equal(read, package.Source);
    Assert.Equal("linux", package.Variant);
    JsonElement entry = Assert.Single(
        package.Manifest.GetProperty("variants").EnumerateObject()).Value[0];
    Assert.Equal("linux", package.Manifest.GetProperty("variants").EnumerateObject().Single().Name);
    Assert.Equal("win-x64", entry.GetProperty("platform").GetString());
    Assert.False(entry.TryGetProperty("hooks", out _));
    Assert.Equal("server.properties", entry.GetProperty("preserve")[0].GetString());
  }

  [Fact]
  public async Task Uninstall_LinuxWorkspace_UninstallsTheServerAndRecordsWinX64() {
    // Arrange
    AddLinuxWorkspace();

    // Act
    await _ws.Service.Uninstall([$"{Server}#linux"], _options);

    // Assert: server.properties matches preserve; no hook command runs.
    Assert.False(_ws.Exists("bedrock_server"));
    Assert.True(_ws.Exists("server.properties"));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal("win-x64", lockFile.Platform);
    Assert.Empty(lockFile.Packages);
    _ws.CommandRunner.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Install_LinuxWorkspaceWithOtherPackage_ThrowsWithoutChanges() {
    // Arrange: only the server of a workspace of linux-x64 is read.
    AddLibAndApp();
    AddLinuxWorkspace(others: $$"""
        {
          "manifest": { "format": 4, "id": "{{App}}", "version": "1.0.0",
            "variants": { "": [ { "side": "server", "platform": "linux-x64" } ] } },
          "variant": "", "explicit": true, "ref": "{{App}}",
          "commit": "{{new string('a', 40)}}", "files": []
        }
        """);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    InvalidOperationException install = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([Lib], _options));
    InvalidOperationException list = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.List());

    // Assert
    Assert.Contains($"'{App}'", install.Message);
    Assert.Contains("win-x64", install.Message);
    Assert.Equal(install.Message, list.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Update_WithoutChanges_RecordsWinX64() {
    // Arrange: protocol/lip.md, "Environment": a workspace operation records its environment,
    // replacing the one recorded, even when it changes nothing.
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "server", "platform": "linux-x64", "packages": [] }
        """);

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("win-x64", (await _ws.Lock()).Platform);
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
  }

  #endregion

  #region Uninstall

  [Fact]
  public async Task Uninstall_ExplicitPackage_RemovesItsUnneededDependencies() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([App], _options);

    // Act
    await _ws.Service.Uninstall([App], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("lib/lib.dll"));
    Assert.False(_ws.Exists("app/app.dll"));
  }

  [Fact]
  public async Task Uninstall_DependencyOfAnotherPackage_KeepsItAsDependency() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([$"{Lib}@1.1.0", App], _options);

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.False((await _ws.Lock()).Packages.Single(p => p.Id == Lib).Explicit);
    Assert.True(_ws.Exists("lib/lib.dll"));
  }

  [Fact]
  public async Task Uninstall_KeptPackagesAtTheirTags_ReadsOnlyTags() {
    // Arrange: lib 1.0.0 is installed, though 1.1.0 is newer; app needs lib.
    AddLibAndApp(withApp2: false);
    await _ws.Service.Install([$"{Lib}@1.0.0", App], _options);
    _ws.Git.ListedTrees.Clear();
    _ws.Git.ListedRefs.Clear();

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert: the tags of lib still point to the installed commit, which names the archive, so
    // no archive is read again, the newest version of lib neither.
    Assert.False((await _ws.Lock()).Packages.Single(p => p.Id == Lib).Explicit);
    Assert.Empty(_ws.Git.ListedTrees);
  }

  [Fact]
  public async Task Uninstall_DependencyPackage_Throws() {
    // Arrange: every named package must be explicitly installed (protocol/lip-uninstall.md).
    AddLibAndApp();
    await _ws.Service.Install([App], _options);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Uninstall([Lib], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Uninstall_NotInstalled_Throws() {
    AddLibAndApp();
    await _ws.Service.Install([Lib], _options);

    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Uninstall([App], _options));
    Assert.Single((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Uninstall_IdentityInOtherCase_RemovesPackage() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([Lib], _options);

    // Act
    await _ws.Service.Uninstall(["Example.COM/Lib"], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Uninstall_SourceWithoutVariant_MatchesEveryVariant() {
    // Arrange: the identities are lib#a and lib#b, so only rule 2 of protocol/lip-uninstall.md
    // matches.
    AddVariantsPackage();
    await _ws.Service.Install([$"{Lib}#a", $"{Lib}#b"], _options);

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("a.dll"));
    Assert.False(_ws.Exists("b.dll"));
  }

  [Fact]
  public async Task Uninstall_IdentityWithVariant_RemovesOnlyThatVariant() {
    // Arrange
    AddVariantsPackage();
    await _ws.Service.Install([$"{Lib}#a", $"{Lib}#b"], _options);

    // Act
    await _ws.Service.Uninstall([$"{Lib}#a"], _options);

    // Assert
    Assert.False(_ws.Exists("a.dll"));
    Assert.Equal("b", _ws.Fs.File.ReadAllText(_ws.Path("b.dll")));
    LockedPackage remaining = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(($"{Lib}#b", true), (remaining.Identity, remaining.Explicit));
  }

  [Fact]
  public async Task Uninstall_SourceWithRef_MatchesOnlyThatRef() {
    // Arrange: lib installed from lib@1.0.0, whose identity is lib.
    AddLibAndApp();
    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);

    // Act & Assert: another ref names nothing; the same ref, in another case, names it.
    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Uninstall([$"{Lib}@1.1.0"], _options));
    await _ws.Service.Uninstall(["example.com/LIB@1.0.0"], _options);
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("lib/lib.dll"));
  }

  [Fact]
  public async Task Uninstall_SourceWithoutRef_MatchesEveryRef() {
    // Arrange: the identity is example.com/lib; the argument is the location in other case
    // with a variant-free, ref-free source.
    _ws.Git.AddBranch(Lib, "main", new() { ["lip.toml"] = LibPackageFile("1.5.0"), ["lib.dll"] = "x" });
    await _ws.Service.Install([$"{Lib}@branch:main"], _options);

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
  }

  [Theory]
  [InlineData("./src")]
  [InlineData("src")]
  public async Task Uninstall_ByLocalPath_RemovesPackageInstalledFromIt(string argument) {
    // Arrange
    AddLocalDirectory("src", "1.0.0", "x");
    await _ws.Service.Install(["./src"], _options);

    // Act
    await _ws.Service.Uninstall([argument], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("out/x.txt"));
  }

  [Fact]
  public async Task Uninstall_ByLocalPathInOtherCase_RemovesPackageInstalledFromIt() {
    // Elsewhere "./SRC" names no existing path, so it is an invalid package argument
    // (protocol/lip.md, "Package arguments").
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows paths are case-insensitive.");

    // Arrange
    AddLocalDirectory("src", "1.0.0", "x");
    await _ws.Service.Install(["./src"], _options);

    // Act
    await _ws.Service.Uninstall(["./SRC"], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("out/x.txt"));
  }

  [Fact]
  public async Task Install_PreservedFileDeletedByPreInstall_RecordsItAsOwned() {
    // Arrange: the file matching preserve exists when the operation is planned, but pre_install
    // deletes it, so it is written and owned (protocol/lip-workspace.md, "Installing and
    // uninstalling").
    _ws.AddFile("cfg.ini", "user");
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "preserve": [ "cfg.ini" ], "hooks": { "pre_install": [ "reset" ] }"""),
      ["cfg.ini"] = "default",
    });
    _ws.CommandRunner.Setup(r => r.Run("reset", _ws.Root, It.IsAny<string>()))
        .Callback(() => _ws.Fs.File.Delete(_ws.Path("cfg.ini")))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Equal("default", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
    Assert.Equal(["cfg.ini"], Assert.Single((await _ws.Lock()).Packages).Files);
  }

  [Fact]
  public async Task Install_DependencyWithInvalidPackageFile_KeepsTheCause() {
    // Arrange: app needs lib, whose only tag has a package file that is no valid TOML.
    _ws.AddTag(Lib, "1.0.0", new() { ["lip.toml"] = "id: [" });
    AddApp("1.0.0", "1.0.0");

    // Act
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Install([App], _options));

    // Assert: the failure keeps the exception behind it, for the failure report.
    Assert.NotNull(ex.InnerException);
  }

  [Fact]
  public async Task Install_WithHooks_PreparesTheSystemBeforeTheJournal() {
    // Arrange (protocol/lip-workspace.md, "Carrying out an operation" step 5).
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("a.txt", "a.txt")
              + """, "hooks": { "pre_install": [ "check" ] }"""),
      ["a.txt"] = "a",
    });
    List<string> events = [];
    _ws.SystemPreparer
        .Setup(p => p.Prepare(
            WorkspaceHarness.Platform, _ws.Root, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
        .Callback(() => events.Add(
            "prepare" + (_ws.Fs.File.Exists(_ws.JournalPath) ? " with journal" : "")))
        .Returns(Task.CompletedTask);
    _ws.CommandRunner.Setup(r => r.Run("check", _ws.Root, It.IsAny<string>()))
        .Callback(() => events.Add("check"))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Equal(["prepare", "check"], events);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Install_PreparesTheSystemWithAcceptRosettaLicense(bool accept) {
    // Arrange (--accept-rosetta-license, protocol/lip-workspace.md, "System dependencies").
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("a.txt", "a.txt")
              + """, "hooks": { "pre_install": [ "check" ] }"""),
      ["a.txt"] = "a",
    });
    _ws.SystemPreparer
        .Setup(p => p.Prepare(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<CancellationToken>()))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([Lib], _options with { AcceptRosettaLicense = accept });

    // Assert
    _ws.SystemPreparer.Verify(
        p => p.Prepare(
            WorkspaceHarness.Platform, _ws.Root, accept, It.IsAny<CancellationToken>()),
        Times.Once);
  }

  [Fact]
  public async Task Install_WithoutHooks_DoesNotPrepareTheSystem() {
    // Arrange
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", WorkspaceHarness.SelfAsset("a.txt", "a.txt")),
      ["a.txt"] = "a",
    });

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    _ws.SystemPreparer.Verify(
        p => p.Prepare(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<CancellationToken>()),
        Times.Never);
  }

  [Fact]
  public async Task Install_PreparingFails_IsAnEarlyFailure() {
    // Arrange (protocol/lip-workspace.md, "Atomicity", rule 1).
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("a.txt", "a.txt")
              + """, "hooks": { "post_install": [ "check" ] }"""),
      ["a.txt"] = "a",
    });
    _ws.SystemPreparer
        .Setup(p => p.Prepare(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(),
            It.IsAny<CancellationToken>()))
        .ThrowsAsync(new SystemDependencyException("no Wine"));

    // Act
    await Assert.ThrowsAsync<SystemDependencyException>(
        () => _ws.Service.Install([Lib], _options));

    // Assert
    Assert.False(_ws.Fs.File.Exists(_ws.Path("a.txt")));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.False(_ws.Fs.File.Exists(_ws.Path(".lip/state.json")));
    _ws.CommandRunner.Verify(
        r => r.Run(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Install_PreInstallBeforeAnyChange_RunsWithTheJournal() {
    // Arrange: mods exists, so pre_install is the first thing the operation does; the journal
    // exists before it runs (protocol/lip-workspace.md, "Carrying out an operation" steps 6 and 7).
    _ws.Fs.Directory.CreateDirectory(_ws.Path("mods"));
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("a.txt", "a.txt")
              + """, "hooks": { "pre_install": [ "check" ] }"""),
      ["a.txt"] = "a",
    });
    bool? journalExisted = null;
    _ws.CommandRunner.Setup(r => r.Run("check", _ws.Root, It.IsAny<string>()))
        .Callback(() => journalExisted = _ws.Fs.File.Exists(_ws.JournalPath))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.True(journalExisted);
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
  }

  [Fact]
  public async Task Uninstall_OnlyHookCommands_RunsThemWithTheJournal() {
    // Arrange: lib owns no file, so uninstalling it changes nothing but runs pre_uninstall
    // (protocol/lip-workspace.md, "Carrying out an operation" step 4 does not apply).
    _ws.Fs.Directory.CreateDirectory(_ws.Path("mods"));
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", """ "hooks": { "pre_uninstall": [ "check" ] }"""),
    });
    await _ws.Service.Install([Lib], _options);
    bool? journalExisted = null;
    _ws.CommandRunner.Setup(r => r.Run("check", _ws.Root, It.IsAny<string>()))
        .Callback(() => journalExisted = _ws.Fs.File.Exists(_ws.JournalPath))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.True(journalExisted);
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.Empty((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Install_PreservedFileWrittenAfterHookThenWrittenByAnother_FailsAndUndoes() {
    // Arrange: unrelated packages: first keeps cfg.ini as planned, but its pre_install deletes it,
    // so first writes and owns it; second, installed after first, then writing it is a failure
    // (protocol/lip-workspace.md, "Installing and uninstalling").
    const string first = "example.com/aaa";
    const string second = "example.com/zzz";
    _ws.AddFile("cfg.ini", "user");
    _ws.AddTag(first, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          first, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "preserve": [ "cfg.ini" ], "hooks": { "pre_install": [ "reset" ] }"""),
      ["cfg.ini"] = "first",
    });
    _ws.AddTag(second, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          second, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "second",
    });
    _ws.CommandRunner.Setup(r => r.Run("reset", _ws.Root, It.IsAny<string>()))
        .Callback(() => _ws.Fs.File.Delete(_ws.Path("cfg.ini")))
        .Returns(Task.CompletedTask);

    // Act & Assert
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => _ws.Service.Install([first, second], _options));
    Assert.Contains("cfg.ini", ex.Message);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    Assert.False(_ws.Exists("cfg.ini"));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
  }

  [Fact]
  public async Task Install_WriteOfFileWrittenByEarlierPackage_FailsAtTheWrite() {
    // Arrange: unrelated packages: first's pre_install deletes cfg.ini, which first was to keep,
    // so first writes and owns it; second writing it then is the failure itself
    // (protocol/lip-workspace.md, "Installing and uninstalling"), so second's post_install never
    // runs.
    const string first = "example.com/aaa";
    const string second = "example.com/zzz";
    _ws.AddFile("cfg.ini", "user");
    _ws.AddTag(first, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          first, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "preserve": [ "cfg.ini" ], "hooks": { "pre_install": [ "reset" ] }"""),
      ["cfg.ini"] = "first",
    });
    _ws.AddTag(second, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          second, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "hooks": { "post_install": [ "second-post" ] }"""),
      ["cfg.ini"] = "second",
    });
    _ws.CommandRunner.Setup(r => r.Run("reset", _ws.Root, It.IsAny<string>()))
        .Callback(() => _ws.Fs.File.Delete(_ws.Path("cfg.ini")))
        .Returns(Task.CompletedTask);

    // Act
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => _ws.Service.Install([first, second], _options));

    // Assert
    Assert.Contains($"'cfg.ini', which belongs to {first}", ex.Message);
    _ws.CommandRunner.Verify(
        r => r.Run("second-post", It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
    Assert.False(_ws.Exists("cfg.ini"));
  }

  [Fact]
  public async Task Uninstall_PurgeMatchesFileThatEarlierHookRestored_DeletesIt() {
    // Arrange: app's post_uninstall restores server.exe, as LeviLamina restores
    // bedrock_server.exe, before lib, uninstalled after it, purges it (protocol/lip-workspace.md,
    // "Atomicity" rule 4).
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("lib.dll", "lib/lib.dll") + """, "purge": [ "server.exe" ]"""),
      ["lib.dll"] = "lib",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("app.dll", "app/app.dll")
              + """, "hooks": { "post_uninstall": [ "restore" ] }"""),
      ["app.dll"] = "app",
    });
    await _ws.Service.Install([App], _options);
    _ws.CommandRunner.Setup(r => r.Run("restore", _ws.Root, It.IsAny<string>()))
        .Callback(() => _ws.AddFile("server.exe", "server"))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Uninstall([App], _options);

    // Assert
    _ws.CommandRunner.Verify(r => r.Run("restore", _ws.Root, It.IsAny<string>()), Times.Once);
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Exists("server.exe"));
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("lib")));
  }

  [Fact]
  public async Task Uninstall_PurgeMatchesFileThatHookCreated_FailureRestoresIt() {
    // Arrange: lib purges server.exe, which app's post_uninstall restores; lib's post_uninstall
    // then fails, so the operation is undone, the restored file included.
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("lib.dll", "lib/lib.dll")
              + """, "purge": [ "server.exe" ], "hooks": { "post_uninstall": [ "fail" ] }"""),
      ["lib.dll"] = "lib",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("app.dll", "app/app.dll")
              + """, "hooks": { "post_uninstall": [ "restore" ] }"""),
      ["app.dll"] = "app",
    });
    await _ws.Service.Install([App], _options);
    _ws.CommandRunner.Setup(r => r.Run("restore", _ws.Root, It.IsAny<string>()))
        .Callback(() => _ws.AddFile("server.exe", "server"))
        .Returns(Task.CompletedTask);
    _ws.CommandRunner.Setup(r => r.Run("fail", _ws.Root, It.IsAny<string>()))
        .ThrowsAsync(new InvalidOperationException("hook failed"));

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Service.Uninstall([App], _options));
    Assert.Equal(2, (await _ws.Lock()).Packages.Count);
    Assert.Equal("server", _ws.Fs.File.ReadAllText(_ws.Path("server.exe")));
    Assert.True(_ws.Exists("lib/lib.dll"));
  }

  [Fact]
  public async Task Uninstall_ByDeletedLocalPath_FailsWithoutChanges() {
    // Arrange: a local path that does not exist is an invalid package argument
    // (protocol/lip.md, "Package arguments"), which names no installed package
    // (protocol/lip-uninstall.md).
    string path = _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "x",
    });
    await _ws.Service.Install(["x.zip"], _options);
    _ws.Fs.File.Delete(path);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentException>(
        () => _ws.Service.Uninstall(["./x.zip"], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Uninstall_FileUriArgument_FailsWithoutChanges() {
    // Arrange: an argument starting with "file://" is invalid (protocol/lip.md, "Package arguments"
    // rule 1), even when it is the recorded source.
    AddLocalDirectory("src", "1.0.0", "x");
    await _ws.Service.Install(["./src"], _options);
    string source = Assert.Single((await _ws.Lock()).Packages).Source;
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentException>(
        () => _ws.Service.Uninstall([source], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  #endregion

  #region Update

  [Fact]
  public async Task Update_NoArguments_UpdatesExplicitPackagesToNewest() {
    // Arrange
    AddLibAndApp(withApp2: false);
    await _ws.Service.Install([App], _options);
    AddApp("2.0.0", ">=1.1.0");
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal(
        [(Lib, "1.1.0", false), (App, "2.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal("app 2.0.0", _ws.Fs.File.ReadAllText(_ws.Path("app/app.dll")));
  }

  [Fact]
  public async Task Update_NothingDiffers_ReplacesNothing() {
    // Arrange
    AddLibAndApp(hook: true);
    await _ws.Service.Install([Lib], _options);
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);
    await _ws.Service.Update([Lib], _options);

    // Assert: the post_install hook ran only for the install.
    _ws.CommandRunner.Verify(r => r.Run("lib-installed", _ws.Root, It.IsAny<string>()), Times.Once);
    Assert.Equal("1.1.0", Assert.Single((await _ws.Lock()).Packages).Version);
  }

  [Fact]
  public async Task Update_TagMovedToOtherCommit_ReplacesPackage() {
    // Arrange
    AddLib("1.0.0");
    await _ws.Service.Install([Lib], _options);
    string moved = _ws.Git.AddTag(Lib, "v1.0.0", new() {
      ["lip.toml"] = LibPackageFile("1.0.0"),
      ["lib.dll"] = "lib moved",
    });
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert: same version, other commit.
    Assert.Equal("lib moved", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
    Assert.Equal(moved, Assert.Single((await _ws.Lock()).Packages).Commit);
  }

  [Fact]
  public async Task Update_BranchAtTheSameCommit_ReplacesNothing() {
    // Arrange
    string commit = _ws.Git.AddBranch(Lib, "main", new() {
      ["lip.toml"] = LibPackageFile("1.0.0", hook: true),
      ["lib.dll"] = "head",
    });
    await _ws.Service.Install([$"{Lib}@branch:main"], _options);
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    _ws.CommandRunner.Verify(r => r.Run("lib-installed", _ws.Root, It.IsAny<string>()), Times.Once);
    Assert.Equal(commit, Assert.Single((await _ws.Lock()).Packages).Commit);
  }

  [Fact]
  public async Task Install_InstalledPackageWhoseTagMoved_IsKeptWithItsRecordedPackageFile() {
    // Arrange: mod a is installed; its tag then moves to a package file whose mod is named B.
    _ws.AddGame();
    AddMod("example.com/a", "A");
    await _ws.Service.Install(["example.com/a"], _options);
    _ws.AddDownload("https://example.com/moved.mcmod", WorkspaceHarness.Mcmod("B"));
    _ws.AddTag("example.com/a", "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/a", "1.0.0",
          """ "assets": [ { "type": "mcmod", "urls": [ "https://example.com/moved.mcmod" ] } ]"""),
    });
    AddMod("example.com/b", "B");
    _ws.Restart();

    // Act: the installed package is reinstalled with the package file the state file records,
    // so its mod name is still A, and b's mod name B does not clash with it.
    await _ws.Service.Install(["example.com/b"], _options);

    // Assert
    Assert.True(_ws.Exists("mods/A/A.dll"));
    Assert.True(_ws.Exists("mods/B/B.dll"));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        ["https://example.com/A.mcmod"],
        lockFile.Packages[0].Manifest.GetProperty("variants").GetProperty("")[0]
            .GetProperty("assets")[0].GetProperty("urls").EnumerateArray()
            .Select(u => u.GetString()));
  }

  [Fact]
  public async Task Update_VersionRefWhoseTagMoved_KeepsTheRecordedCommit() {
    // Arrange
    AddLib("1.0.0");
    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);
    _ws.Git.AddTag(Lib, "v1.0.0", new() { ["lip.toml"] = LibPackageFile("1.0.0"), ["lib.dll"] = "moved" });
    AddLib("1.1.0");
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(("1.0.0", $"{Lib}@1.0.0"), (package.Version, package.Source));
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Update_SourceWithoutRef_MovesBackToVersionTags() {
    // Arrange
    AddLibAndApp();
    _ws.Git.AddBranch(Lib, "main", new() { ["lip.toml"] = LibPackageFile("1.5.0"), ["lib.dll"] = "head" });
    await _ws.Service.Install([$"{Lib}@branch:main"], _options);

    // Act
    await _ws.Service.Update([Lib], _options);

    // Assert
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(("1.1.0", Lib, true), (package.Version, package.Source, package.Explicit));
    Assert.Equal("lib 1.1.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Update_AssetChanged_ReplacesNothing() {
    // Arrange: same tag, but the asset its URL serves changes.
    _ws.AddDownload("https://example.com/data.zip", WorkspaceHarness.Zip(new() { ["d.txt"] = "1" }));
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Lib, "1.0.0", """
          "assets": [ { "type": "zip", "urls": [ "https://example.com/data.zip" ],
            "place": [ { "src": "d.txt", "dest": "d.txt" } ] } ]
          """),
    });
    await _ws.Service.Install([Lib], _options);
    byte[] changed = WorkspaceHarness.Zip(new() { ["d.txt"] = "2" });
    _ws.AddDownload("https://example.com/data.zip", changed);
    ClearCache();
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert: same identity, version and commit (protocol/lip-workspace.md, "Operations").
    Assert.Equal("1", _ws.Fs.File.ReadAllText(_ws.Path("d.txt")));
  }

  [Fact]
  public async Task Update_LocalZipOfSameVersion_ReplacesNothing() {
    // Arrange
    _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "v1",
    });
    await _ws.Service.Install(["x.zip"], _options);
    _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "v2",
    });

    // Act
    await _ws.Service.Update([], _options);

    // Assert: a ZIP archive has no commit, and the version is the same.
    Assert.Equal("v1", _ws.Fs.File.ReadAllText(_ws.Path("x.txt")));
  }

  [Fact]
  public async Task Update_LocalDirectoryOfSameVersion_ReplacesNothing() {
    // Arrange
    AddLocalDirectory("src", "1.0.0", "v1");
    await _ws.Service.Install(["./src"], _options);
    AddLocalDirectory("src", "1.0.0", "v2");

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("v1", _ws.Fs.File.ReadAllText(_ws.Path("out/x.txt")));

    // Act: a new version is a new package.
    AddLocalDirectory("src", "1.0.1", "v3");
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("v3", _ws.Fs.File.ReadAllText(_ws.Path("out/x.txt")));
    Assert.Equal("1.0.1", Assert.Single((await _ws.Lock()).Packages).Version);
  }

  [Fact]
  public async Task Update_NoArgumentsSourceGivesOtherIdentity_ReplacesThePackage() {
    // Arrange: the local ZIP file now holds a package of another id.
    _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "x",
    });
    await _ws.Service.Install(["x.zip"], _options);
    _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/y", "1.0.0", WorkspaceHarness.SelfAsset("y.txt", "y.txt")),
      ["y.txt"] = "y",
    });

    // Act
    await _ws.Service.Update([], _options);

    // Assert: it differs in identity (protocol/lip-workspace.md, "Operations" "Updating").
    Assert.Equal(
        [("example.com/y", "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.False(_ws.Exists("x.txt"));
    Assert.Equal("y", _ws.Fs.File.ReadAllText(_ws.Path("y.txt")));
  }

  [Fact]
  public async Task Update_NoArgumentsTwoSourcesGiveSameIdentity_Fails() {
    // Arrange: a.zip now holds b 2.0.0, while b.zip still holds b 1.0.0.
    _ws.AddZip("a.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/a", "1.0.0", WorkspaceHarness.SelfAsset("a.txt", "a.txt")),
      ["a.txt"] = "a",
    });
    _ws.AddZip("b.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/b", "1.0.0", WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
      ["b.txt"] = "b1",
    });
    await _ws.Service.Install(["a.zip", "b.zip"], _options);
    _ws.AddZip("a.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/b", "2.0.0", WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
      ["b.txt"] = "b2",
    });

    // Act & Assert: both requests cannot be satisfied by one package of that identity
    // (protocol/lip-workspace.md, "Valid states").
    await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Update([], _options));
    Assert.Equal(
        [("example.com/a", "1.0.0", true), ("example.com/b", "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal("b1", _ws.Fs.File.ReadAllText(_ws.Path("b.txt")));
  }

  [Fact]
  public async Task Update_NoArgumentsTwoSourcesGiveSamePackage_ReplacesWithIt() {
    // Arrange: a.zip now holds the package b.zip holds.
    _ws.AddZip("a.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/a", "1.0.0", WorkspaceHarness.SelfAsset("a.txt", "a.txt")),
      ["a.txt"] = "a",
    });
    Dictionary<string, string> b = new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/b", "1.0.0", WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
      ["b.txt"] = "b",
    };
    _ws.AddZip("b.zip", b);
    await _ws.Service.Install(["a.zip", "b.zip"], _options);
    string source = (await _ws.Lock()).Packages.Single(p => p.Id == "example.com/b").Source;
    _ws.AddZip("a.zip", b);

    // Act
    await _ws.Service.Update([], _options);

    // Assert: one package satisfies both requests; b is not replaced, so it keeps its source
    // (protocol/lip-workspace.md, "Operations").
    Assert.Equal(
        [("example.com/b", "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.False(_ws.Exists("a.txt"));
    Assert.Equal(source, Assert.Single((await _ws.Lock()).Packages).Source);
  }

  [Fact]
  public async Task Update_NoArgumentsSourceGivesPackageKeptAsItIs_Fails() {
    // Arrange: a.zip now holds b 2.0.0, while b.zip, which b 1.0.0 was installed from, is gone.
    _ws.AddZip("a.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/a", "1.0.0", WorkspaceHarness.SelfAsset("a.txt", "a.txt")),
      ["a.txt"] = "a",
    });
    string path = _ws.AddZip("b.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/b", "1.0.0", WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
      ["b.txt"] = "b1",
    });
    await _ws.Service.Install(["a.zip", "b.zip"], _options);
    _ws.AddZip("a.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/b", "2.0.0", WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
      ["b.txt"] = "b2",
    });
    _ws.Fs.File.Delete(path);

    // Act & Assert: b is kept as it is (protocol/lip-update.md), so a's request for b 2.0.0
    // cannot be satisfied (protocol/lip-workspace.md, "Valid states").
    await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Update([], _options));
    Assert.Equal(
        [("example.com/a", "1.0.0", true), ("example.com/b", "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal("b1", _ws.Fs.File.ReadAllText(_ws.Path("b.txt")));
  }

  [Fact]
  public async Task Update_LocalPathGone_KeepsPackageAndWarns() {
    // Arrange
    string path = _ws.AddZip("x.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/x", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")),
      ["x.txt"] = "v1",
    });
    await _ws.Service.Install([path], _options);
    _ws.Fs.File.Delete(path);

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("v1", _ws.Fs.File.ReadAllText(_ws.Path("x.txt")));
    Assert.Contains(_ws.Warnings, w => w.Contains("does not exist any more"));
    Assert.Single((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Update_Dependency_BecomesExplicitlyInstalled() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([App], _options);

    // Act
    await _ws.Service.Update([Lib], _options);

    // Assert
    Assert.True((await _ws.Lock()).Packages.Single(p => p.Id == Lib).Explicit);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Update_NewestVersionNeedsNewerDependencyPackage_UpdatesBoth(bool withArgument) {
    // Arrange: lib 1.0.0 is a dependency package of app 1.0.0; app 2.0.0 needs lib >=1.1.0.
    AddLibAndApp(withApp2: false);
    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);
    await _ws.Service.Install([App], _options);
    await _ws.Service.Uninstall([Lib], _options);
    AddApp("2.0.0", ">=1.1.0");
    _ws.Restart();

    // Act
    await _ws.Service.Update(withArgument ? [App] : [], _options);

    // Assert: a remote repository without a ref gives its highest version tag, and the dependency
    // package gives way (protocol/lip-workspace.md, "Operations", protocol/lip-update.md).
    Assert.Equal(
        [(Lib, "1.1.0", false), (App, "2.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal("lib 1.1.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Update_DependencyPackagesThatFit_KeepTheirVersions(bool withArgument) {
    // Arrange: a needs d, installed at 1.0.0; then a 1.1.0 and d 2.0.0 are tagged.
    AddPackage("example.com/d", "1.0.0");
    AddPackage("example.com/a", "1.0.0", "example.com/d", ">=1.0.0");
    await _ws.Service.Install(["example.com/a"], _options);
    AddPackage("example.com/d", "2.0.0");
    AddPackage("example.com/a", "1.1.0", "example.com/d", ">=1.0.0");
    _ws.Restart();

    // Act
    await _ws.Service.Update(withArgument ? ["example.com/a"] : [], _options);

    // Assert: d is updated only as far as Section 3 requires (protocol/lip-update.md).
    Assert.Equal(
        [("example.com/d", "1.0.0", false), ("example.com/a", "1.1.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Update_LocalPathOfSameVersionWithOtherDependencies_KeepsTheRecordedOnes(
      bool withArgument) {
    // Arrange: the local package needs lib; then its package file drops the dependency.
    AddLib("1.0.0");
    _ws.AddFile("src/x.txt", "x");
    _ws.AddFile("src/lip.toml", WorkspaceHarness.LipToml("example.com/local", "1.0.0",
        $$""" "deps": { "{{Lib}}": ">=1.0.0" }, """ + WorkspaceHarness.SelfAsset("x.txt", "x.txt")));
    await _ws.Service.Install(["./src"], _options);
    _ws.AddFile("src/lip.toml", WorkspaceHarness.LipToml(
        "example.com/local", "1.0.0", WorkspaceHarness.SelfAsset("x.txt", "x.txt")));
    LockFile before = await _ws.Lock();

    // Act
    await _ws.Service.Update(withArgument ? ["./src"] : [], _options);

    // Assert: the package is not replaced, so its recorded package file, which needs lib, stays
    // (protocol/lip-workspace.md, "Valid states" rule 2 and "Operations").
    LockFile after = await _ws.Lock();
    Assert.Equal(
        [(Lib, "1.0.0", false), ("example.com/local", "1.0.0", true)],
        (await _ws.Service.List()).Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.Equal(
        before.Packages[1].Manifest.GetRawText(), after.Packages[1].Manifest.GetRawText());
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Update_TwoArgumentsOfOneIdentity_SatisfiesBoth() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([Lib], _options);

    // Act: lib 1.0.0 of lib@1.0.0 stands in for the request of lib (protocol/lip-workspace.md,
    // "Valid states").
    await _ws.Service.Update([Lib, $"{Lib}@1.0.0"], _options);

    // Assert
    LockedPackage lib = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(("1.0.0", $"{Lib}@1.0.0"), (lib.Version, lib.Source));
    Assert.Equal("lib 1.0.0", _ws.Fs.File.ReadAllText(_ws.Path("lib/lib.dll")));
  }

  [Fact]
  public async Task Update_TwoArgumentsOfOneIdentityGivingTheInstalledPackage_RecordsTheRef() {
    // Arrange: lib 1.0.0 is installed from lib, which gives it again.
    AddLib("1.0.0");
    await _ws.Service.Install([Lib], _options);

    // Act
    await _ws.Service.Update([Lib, $"{Lib}@1.0.0"], _options);

    // Assert: only its own candidates satisfy lib@1.0.0 (protocol/lip-workspace.md, "Valid
    // states").
    LockedPackage lib = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(("1.0.0", $"{Lib}@1.0.0"), (lib.Version, lib.Source));
  }

  [Fact]
  public async Task Update_TwoArgumentsOfOneIdentityNoPackageSatisfies_Fails() {
    // Arrange
    AddLibAndApp();
    await _ws.Service.Install([Lib], _options);

    // Act & Assert: no one package satisfies both requests (protocol/lip-workspace.md, "Valid
    // states").
    await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Update([$"{Lib}@1.0.0", $"{Lib}@1.1.0"], _options));
    LockedPackage lib = Assert.Single((await _ws.Lock()).Packages);
    Assert.Equal(("1.1.0", Lib), (lib.Version, lib.Source));
  }

  [Fact]
  public async Task Update_NotInstalled_Throws() {
    AddLibAndApp();

    await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Update([App], _options));
    Assert.False(_ws.Fs.File.Exists(_ws.LockPath));
  }

  #endregion

  #region Reinstalling and list

  [Fact]
  public async Task Install_ModWithDependency_WritesItsManifestAsItIs() {
    // Arrange
    _ws.AddGame();
    AddMod("example.com/base", "Base");
    AddMod("example.com/top", "Top", """ "deps": { "example.com/base": "^1.0.0" }, """);

    // Act
    await _ws.Service.Install(["example.com/top"], _options);

    // Assert: lip reads only the "name" of manifest.json and never changes it.
    using JsonDocument top = JsonDocument.Parse(
        _ws.Fs.File.ReadAllText(_ws.Path("mods/Top/manifest.json")));
    Assert.Equal("Top", top.RootElement.GetProperty("name").GetString());
    Assert.False(top.RootElement.TryGetProperty("dependencies", out _));
    Assert.True(_ws.Exists("mods/Base/manifest.json"));
  }

  [Fact]
  public async Task List_ReturnsPackagesInInstallationOrder() {
    // Arrange
    AddLibAndApp();
    AddVariantsPackage("example.com/var");
    await _ws.Service.Install([App, "example.com/var#a"], _options);

    // Act
    IReadOnlyList<InstalledPackage> packages = await _ws.Service.List();

    // Assert
    Assert.Equal(
        [(Lib, "1.1.0", false), (App, "2.0.0", true), ("example.com/var#a", "1.0.0", true)],
        packages.Select(p => (p.Identity, p.Version, p.Explicit)));
  }

  [Fact]
  public async Task List_NewWorkspace_IsEmpty() {
    Assert.Empty(await _ws.Service.List());
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path(".lip")));
  }

  #endregion

  #region Environment

  [Fact]
  public async Task Install_InstalledPackageWithoutEntryForThePlatform_FailsWithoutChanges() {
    // Arrange: the package file the state file records for lib has an entry for linux-x64 only,
    // so it is no candidate for win-x64 (protocol/lip-workspace.md, "Valid states").
    AddLib("1.0.0");
    _ws.AddFile(".lip/state.json", $$"""
        {
          "format": 4, "side": "server", "platform": "win-x64",
          "packages": [ {
            "manifest": { "format": 4, "id": "{{Lib}}", "version": "1.0.0",
              "variants": { "": [ { "side": "server", "platform": "linux-x64" } ] } },
            "variant": "", "explicit": true, "ref": "{{Lib}}",
            "commit": "{{new string('a', 40)}}", "files": []
          } ]
        }
        """);
    const string any = "example.com/any";
    _ws.AddTag(any, "1.0.0", new() { ["lip.toml"] = WorkspaceHarness.LipToml(any, "1.0.0") });
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install([any], _options));

    // Assert
    Assert.Contains($"'{Lib}'", ex.Message);
    Assert.DoesNotContain("--platform", ex.ToString());
    Assert.Equal(before, WorkspaceSnapshot());
  }

  #endregion

  #region Invalid state files

  [Theory]
  [InlineData(".lip/state.json", """{ "format": "bf45b1", "side": "server", "packages": [] }""")]
  [InlineData(".lip/state.json", """{ "format_version": 3, "packages": [] }""")]
  [InlineData(".lip/state.json", """{ "format": 4, "side": "server", "platform": "win-x64", "packages": [ { } ] }""")]
  public async Task Operations_InvalidWorkspaceFile_FailWithoutChanges(string file, string content) {
    // Arrange
    AddLibAndApp();
    _ws.AddFile(file, content);
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Service.Install([Lib], _options));
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Service.Uninstall([Lib], _options));
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Service.Update([], _options));
    await Assert.ThrowsAnyAsync<Exception>(_ws.Service.List);
    Assert.Equal(before, WorkspaceSnapshot());
    Assert.False(_ws.Exists("lib/lib.dll"));
  }

  #endregion

  #region Layout

  [Fact]
  public async Task Install_PackageWritingNothing_CreatesNoMods() {
    // Arrange: an install that writes no file makes no change (protocol/lip-workspace.md, "Terms"
    // and "Environment and layout").
    AddEmptyLib();

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("mods")));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.Equal(Lib, Assert.Single((await _ws.Lock()).Packages).Id);
  }

  [Fact]
  public async Task Install_OnlyKeptPreservedFileModsIsALink_Succeeds() {
    // Arrange: the only file the package places exists and matches preserve, and no hook command
    // runs, so it is kept and the operation makes no change (protocol/lip-workspace.md,
    // "Environment and layout" and "Installing and uninstalling").
    _ws.AddFile("cfg.ini", "user");
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0",
          WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini") + """, "preserve": [ "cfg.ini" ]"""),
      ["cfg.ini"] = "default",
    });
    LinkMods();

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Equal("user", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.Empty(Assert.Single((await _ws.Lock()).Packages).Files);
  }

  [Fact]
  public async Task Install_OnlyHookCommands_RunsThemWithoutCreatingMods() {
    // Arrange: hook commands alone are no change, but they run with the journal
    // (protocol/lip-workspace.md, "Carrying out an operation").
    AddEmptyLib(""" "hooks": { "pre_install": [ "check" ] }""");
    bool? journalExisted = null;
    _ws.CommandRunner.Setup(r => r.Run("check", _ws.Root, It.IsAny<string>()))
        .Callback(() => journalExisted = _ws.Fs.File.Exists(_ws.JournalPath))
        .Returns(Task.CompletedTask);

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.True(journalExisted);
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("mods")));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
  }

  [Fact]
  public async Task Install_PackageWritingNothingModsIsALink_Succeeds() {
    // Arrange
    AddEmptyLib();
    LinkMods();

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.Single((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Install_PackageWritingNothingDryRun_ReportsNoMods() {
    // Arrange
    AddEmptyLib();

    // Act
    await _ws.Service.Install([Lib], _options with { DryRun = true });

    // Assert
    _ws.Ui.Verify(
        u => u.PrintInfo("Dry run: would create the directory mods/"), Times.Never);
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("mods")));
  }

  [Fact]
  public async Task Install_PackageWritingFiles_CreatesMods() {
    // Arrange
    AddLib("1.0.0");

    // Act
    await _ws.Service.Install([Lib], _options);

    // Assert
    Assert.True(_ws.Fs.Directory.Exists(_ws.Path("mods")));
    Assert.True(_ws.Exists("lib/lib.dll"));
  }

  [Fact]
  public async Task Install_PackageWritingFilesModsIsALink_ThrowsWithoutChanges() {
    // Arrange
    AddLib("1.0.0");
    LinkMods();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<WorkspaceLayoutException>(
        () => _ws.Service.Install([Lib], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Uninstall_PackageOwningNothing_CreatesNoMods() {
    // Arrange
    AddEmptyLib();
    await _ws.Service.Install([Lib], _options);

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("mods")));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.Empty((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Uninstall_PackageOwningNothingModsIsALink_Succeeds() {
    // Arrange
    AddEmptyLib();
    await _ws.Service.Install([Lib], _options);
    LinkMods();

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
  }

  [Fact]
  public async Task Uninstall_PackageWithPurgeAndHooksModsIsALink_ThrowsWithoutChanges() {
    // Arrange: purge matches when it runs (protocol/lip-workspace.md, "Atomicity" rule 4), after
    // hook commands that may create what it matches, so it may change the workspace even when
    // nothing matches now.
    AddEmptyLib(""" "purge": [ "cache/" ], "hooks": { "pre_uninstall": [ "make-cache" ] }""");
    await _ws.Service.Install([Lib], _options);
    LinkMods();
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act & Assert
    await Assert.ThrowsAsync<WorkspaceLayoutException>(
        () => _ws.Service.Uninstall([Lib], _options));
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Uninstall_PackageWithPurgeMatchingNothingNoHooks_CreatesNoMods() {
    // Arrange: without hook commands the workspace stays as planned, and purge matches nothing.
    AddEmptyLib(""" "purge": [ "cache/" ]""");
    await _ws.Service.Install([Lib], _options);
    LinkMods();

    // Act
    await _ws.Service.Uninstall([Lib], _options);

    // Assert
    Assert.Empty((await _ws.Lock()).Packages);
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
  }

  /// Version 1.0.0 of lib with no asset; entry holds extra members of its entry.
  private void AddEmptyLib(string entry = "") => _ws.AddTag(Lib, "1.0.0", new() {
    ["lip.toml"] = WorkspaceHarness.LipToml(Lib, "1.0.0", entry),
  });

  /// Makes mods a link to the directory shared.
  private void LinkMods() {
    _ws.Fs.AddDirectory(_ws.Path("shared"));
    _ws.Fs.Directory.CreateSymbolicLink(_ws.Path("mods"), "shared");
  }

  #endregion

  /// The files, directories and links of the workspace, without lip's cache outside it.
  private SortedDictionary<string, string> WorkspaceSnapshot() => new(
      _ws.Snapshot().Where(e => e.Key.StartsWith(_ws.Root, StringComparison.Ordinal))
          .ToDictionary(e => e.Key, e => e.Value),
      StringComparer.Ordinal);

  /// Deletes lip's cache, as lip cache clean in another process does.
  private void ClearCache() {
    if (_ws.Fs.Directory.Exists(LipDirectories.Cache)) {
      _ws.Fs.Directory.Delete(LipDirectories.Cache, recursive: true);
    }
  }


  /// A TOML file as the JSON value it represents.
  private static JsonNode? Toml(string toml) {
    using JsonDocument document = TomlJson.Parse(toml);
    return JsonNode.Parse(document.RootElement.GetRawText());
  }

  private static string LibPackageFile(string version, bool hook = false) => WorkspaceHarness.LipToml(
      Lib,
      version,
      WorkspaceHarness.SelfAsset("lib.dll", "lib/lib.dll")
          + (hook ? """, "hooks": { "post_install": [ "lib-installed" ] }""" : ""));

  private void AddLib(string version, bool hook = false) => _ws.AddTag(Lib, version, new() {
    ["lip.toml"] = LibPackageFile(version, hook),
    ["lib.dll"] = $"lib {version}",
  });

  private void AddApp(string version, string libRange) => _ws.AddTag(App, version, new() {
    ["lip.toml"] = WorkspaceHarness.LipToml(
        App,
        version,
        $$""" "deps": { "{{Lib}}": "{{libRange}}" }, """
            + WorkspaceHarness.SelfAsset("app.dll", "app/app.dll")),
    ["app.dll"] = $"app {version}",
  });

  /// A version of a package placing &lt;name&gt;.txt, with dependencies given as pairs of
  /// source and range.
  private void AddPackage(string id, string version, params string[] dependencies) {
    string name = id[(id.LastIndexOf('/') + 1)..];
    string deps = string.Join(", ", dependencies.Chunk(2).Select(d => $"\"{d[0]}\": \"{d[1]}\""));
    _ws.AddTag(id, version, new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          id,
          version,
          $$""" "deps": { {{deps}} }, """ + WorkspaceHarness.SelfAsset($"{name}.txt", $"{name}.txt")),
      [$"{name}.txt"] = $"{name} {version}",
    });
  }

  /// lib 1.0.0 and 1.1.0; app 1.0.0 (lib >=1.0.0) and 2.0.0 (lib >=1.1.0).
  private void AddLibAndApp(bool withApp2 = true, bool hook = false) {
    AddLib("1.0.0", hook);
    AddLib("1.1.0", hook);
    AddApp("1.0.0", ">=1.0.0");
    if (withApp2) {
      AddApp("2.0.0", ">=1.1.0");
    }
  }

  /// Version 1.0.0 of a package whose variants "a" and "b" place a.dll and b.dll.
  private void AddVariantsPackage(string id = Lib) => _ws.AddTag(id, "1.0.0", new() {
    ["lip.toml"] = WorkspaceHarness.Toml($$"""
        {
          "format": 4,
          "id": "{{id}}",
          "version": "1.0.0",
          "variants": {
            "a": [ { "side": "server", "platform": "{{WorkspaceHarness.Platform}}",
              "assets": [ { "type": "self", "place": [ { "src": "a.dll", "dest": "a.dll" } ] } ] } ],
            "b": [ { "side": "server", "platform": "{{WorkspaceHarness.Platform}}",
              "assets": [ { "type": "self", "place": [ { "src": "b.dll", "dest": "b.dll" } ] } ] } ]
          }
        }
        """),
    ["a.dll"] = "a",
    ["b.dll"] = "b",
  });

  /// A local directory holding a package example.com/local placing x.txt at out/x.txt.
  private void AddLocalDirectory(string relative, string version, string content) {
    _ws.AddFile($"{relative}/lip.toml", WorkspaceHarness.LipToml(
        "example.com/local", version, WorkspaceHarness.SelfAsset("x.txt", "out/x.txt")));
    _ws.AddFile($"{relative}/x.txt", content);
  }

  /// Version 1.0.0 of a mod: a package whose asset of type "mcmod" is
  /// https://example.com/&lt;name&gt;.mcmod; entry holds extra members, each followed by a comma.
  private void AddMod(string id, string name, string entry = "") {
    string url = $"https://example.com/{name}.mcmod";
    _ws.AddDownload(url, WorkspaceHarness.Mcmod(name));
    _ws.AddTag(id, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(id, "1.0.0",
          $$"""{{entry}} "assets": [ { "type": "mcmod", "urls": [ "{{url}}" ] } ]"""),
    });
  }

  #region Dependency file overrides

  [Fact]
  public async Task Install_DependentOverridesFile_AndUninstallRestoresOriginalAndPrunesBackup() {
    // Arrange
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "lib-default",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "app-override",
    });

    await _ws.Service.Install([Lib], _options);
    Assert.Equal("lib-default", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // Act: install App overriding Lib's cfg.ini
    await _ws.Service.Install([App], _options);

    // Assert: overridden content in place and recorded in state.json
    Assert.Equal("app-override", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
    LockFile lockAfterInstall = await _ws.Lock();
    LockedPackage appPkg = lockAfterInstall.Packages.Single(p => p.Identity == App);
    FileOverride ov = Assert.Single(appPkg.Overrides!);
    Assert.Equal("cfg.ini", ov.Path);
    Assert.Equal(Lib, ov.Owner);
    string overridesDir = new LockStore(_ws.Fs).GetOverridesDirectory(_ws.Root);
    Assert.True(_ws.Fs.File.Exists(_ws.Fs.Path.Join(overridesDir, ov.Backup)));

    // Act: uninstall App
    await _ws.Service.Uninstall([App], _options);

    // Assert: Lib's original file is restored and backup is pruned
    Assert.Equal("lib-default", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
    Assert.False(_ws.Fs.Directory.Exists(overridesDir));

    // Uninstalling Lib now deletes the restored file
    await _ws.Service.Uninstall([Lib], _options);
    Assert.False(_ws.Exists("cfg.ini"));
  }

  [Fact]
  public async Task Install_MultiLayerOverrideStack_RestoresLayerByLayer() {
    // Arrange: top -> mid -> base, all three write cfg.ini
    const string top = "example.com/top";
    const string mid = "example.com/mid";
    const string basePkg = "example.com/base";
    _ws.AddTag(basePkg, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          basePkg, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "base",
    });
    _ws.AddTag(mid, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          mid, "1.0.0",
          $$""" "deps": { "{{basePkg}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "mid",
    });
    _ws.AddTag(top, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          top, "1.0.0",
          $$""" "deps": { "{{mid}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "top",
    });

    await _ws.Service.Install([basePkg], _options);
    await _ws.Service.Install([mid], _options);
    await _ws.Service.Install([top], _options);
    Assert.Equal("top", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // Act & Assert: uninstall top -> restores mid
    await _ws.Service.Uninstall([top], _options);
    Assert.Equal("mid", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // Act & Assert: uninstall mid -> restores base
    await _ws.Service.Uninstall([mid], _options);
    Assert.Equal("base", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
  }

  [Fact]
  public async Task Install_TransitiveDependencyOverride_SucceedsAndRestores() {
    // Arrange: top -> mid -> base; top overrides base's file directly
    const string top = "example.com/top";
    const string mid = "example.com/mid";
    const string basePkg = "example.com/base";
    _ws.AddTag(basePkg, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          basePkg, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "base",
    });
    _ws.AddTag(mid, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          mid, "1.0.0", $$""" "deps": { "{{basePkg}}": "1.0.0" }"""),
    });
    _ws.AddTag(top, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          top, "1.0.0",
          $$""" "deps": { "{{mid}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "top",
    });

    await _ws.Service.Install([basePkg], _options);
    await _ws.Service.Install([top], _options);
    Assert.Equal("top", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    await _ws.Service.Uninstall([top], _options);
    Assert.Equal("base", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
  }

  [Fact]
  public async Task Install_OverrideWithPreserve_WritesOverDependencyAndKeepsOnUninstall() {
    // Arrange: App has preserve = ["cfg.ini"] and depends on Lib which owns cfg.ini
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "lib-default",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "preserve": [ "cfg.ini" ]"""),
      ["cfg.ini"] = "app-override",
    });

    // Act: install App in one go (Lib first, then App overrides Lib even though preserve matches)
    await _ws.Service.Install([Lib], _options);
    await _ws.Service.Install([App], _options);
    Assert.Equal("app-override", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // User edits cfg.ini, then uninstalls App -> preserved file stays untouched
    _ws.AddFile("cfg.ini", "user-edited");
    await _ws.Service.Uninstall([App], _options);
    Assert.Equal("user-edited", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
  }

  [Fact]
  public async Task Update_OverriddenDependency_ReinstallsOverriderWithNewBackup() {
    // Arrange: App overrides Lib's cfg.ini; Lib updates from 1.0.0 to 1.1.0
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "lib-v1",
    });
    _ws.AddTag(Lib, "1.1.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.1.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "lib-v2",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "^1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "app-override",
    });

    await _ws.Service.Install([$"{Lib}@1.0.0"], _options);
    await _ws.Service.Install([App], _options);
    Assert.Equal("app-override", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // Act: update Lib to 1.1.0 while App stays at 1.0.0
    await _ws.Service.Update([Lib], _options);
    Assert.Equal("app-override", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));

    // Uninstall App -> should restore Lib v2's file, not v1's
    await _ws.Service.Uninstall([App], _options);
    Assert.Equal("lib-v2", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
  }

  [Fact]
  public async Task Install_OverrideFailsInPostInstall_RollsBackToOriginalFile() {
    // Arrange
    _ws.AddTag(Lib, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          Lib, "1.0.0", WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")),
      ["cfg.ini"] = "lib-default",
    });
    _ws.AddTag(App, "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          App, "1.0.0",
          $$""" "deps": { "{{Lib}}": "1.0.0" }, """
              + WorkspaceHarness.SelfAsset("cfg.ini", "cfg.ini")
              + """, "hooks": { "post_install": [ "boom" ] }"""),
      ["cfg.ini"] = "app-override",
    });
    _ws.CommandRunner.Setup(r => r.Run("boom", _ws.Root, It.IsAny<string>()))
        .ThrowsAsync(new InvalidOperationException("hook failed"));

    await _ws.Service.Install([Lib], _options);

    // Act & Assert
    await Assert.ThrowsAsync<McmodInstallException>(() => _ws.Service.Install([App], _options));
    Assert.Equal("lib-default", _ws.Fs.File.ReadAllText(_ws.Path("cfg.ini")));
    Assert.Single((await _ws.Lock()).Packages);
  }

  #endregion
}
