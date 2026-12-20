using System.Text.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;

using EngineOptions = Lip.Sdk.Engine.EngineOptions;
using PlannedAction = Lip.Sdk.Engine.PlannedActions;
using PlannedPackage = Lip.Sdk.Engine.PlannedPackage;

namespace Lip.Sdk.Tests.Mcmod;

/// The role variants of the workspaces of the client (protocol/lip-workspace.7.scd, "Role variants";
/// protocol/state.json.5.scd, "The origin of a package file") through the whole pipeline of
/// WorkspaceHarness, with an engine of the side client (EngineOptions).
public class RoleVariantsTests {
  /// A package released with a tooth.json at 1.0.0, its client build in "client", and with a
  /// lip.toml at 2.0.0, its client build in "".
  private const string X = "example.com/x";

  /// A mod read from a tooth.json that depends on "X#client".
  private const string Mod = "example.com/mod";

  private const string Marker = "x-levilauncher-read-from";

  private static readonly OperationOptions _options = new();

  private readonly WorkspaceHarness _ws = new() {
    Engine = new EngineOptions("client", WorkspaceHarness.Platform) { LegacyRoleVariants = true },
  };

  public RoleVariantsTests() {
    _ws.Restart();
    _ws.AddTag(X, "1.0.0", new() {
      ["tooth.json"] = WorkspaceHarness.Tooth(X, "1.0.0", "x/client.dll", label: "client"),
      ["file.dll"] = "x client 1.0.0",
    });
    _ws.AddTag(X, "2.0.0", new() {
      ["lip.toml"] = ClientToml(X, "2.0.0", WorkspaceHarness.SelfAsset("x.dll", "x/x.dll")),
      ["x.dll"] = "x 2.0.0",
    });
  }

  /// A lip.toml whose variant "" has one entry for (client, Platform) with the given members.
  private static string ClientToml(string id, string version, string entry = "") =>
      WorkspaceHarness.Toml($$"""
          {
            "format": 4, "id": "{{id}}", "version": "{{version}}",
            "info": { "name": "Name of {{id}}", "description": "About {{id}}", "tags": ["a", "b"] },
            "variants": {
              "": [ { "side": "client", "platform": "{{WorkspaceHarness.Platform}}"{{(entry == "" ? "" : ", " + entry)}} } ]
            }
          }
          """);

  private void AddMod(string range) => _ws.AddTag(Mod, "1.0.0", new() {
    ["tooth.json"] = WorkspaceHarness.Tooth(
        Mod, "1.0.0", "mod/mod.dll", $$"""{ "{{X}}#client": "{{range}}" }"""),
    ["file.dll"] = "mod 1.0.0",
  });

  private static string? ReadFrom(LockedPackage package) =>
      package.Manifest.TryGetProperty(Marker, out JsonElement value) ? value.GetString() : null;

  [Fact]
  public async Task Install_ToothJsonModOnClientVariant_GetsTheLipTomlReleaseAsX() {
    // Arrange
    AddMod(">=1.0.0");

    // Act
    await _ws.Service.Install([Mod], _options);

    // Assert: rule 1, and the origin of each package is recorded (rule 4).
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        [(X, "2.0.0", false, "lip.toml"), (Mod, "1.0.0", true, "tooth.json")],
        lockFile.Packages.Select(p => (p.Identity, p.Version, p.Explicit, ReadFrom(p))));
    Assert.Equal(X, lockFile.Packages[0].Ref);
    Assert.True(_ws.Exists("x/x.dll"));
    InstalledPackage x = Assert.Single(await _ws.List(), p => p.Identity == X);
    Assert.Equal(("Name of example.com/x", "About example.com/x", "a,b", false, X),
        (x.Name, x.Description, string.Join(',', x.Tags), x.FromToothJson, x.Id));
    Assert.True(Assert.Single(await _ws.List(), p => p.Identity == Mod).FromToothJson);
  }

  [Fact]
  public async Task Install_WithoutTheOption_ReadsTheDependencyAsWritten() {
    // Arrange
    _ws.Engine = new EngineOptions("client", WorkspaceHarness.Platform);
    _ws.Restart();
    AddMod(">=1.0.0");

    // Act
    await _ws.Service.Install([Mod], _options);

    // Assert
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        [($"{X}#client", "1.0.0", null), (Mod, "1.0.0", null)],
        lockFile.Packages.Select(p => (p.Identity, p.Version, ReadFrom(p))));
  }

  [Fact]
  public async Task Install_OnTheServer_TheOptionDoesNotApply() {
    // Arrange: the side server reads no client label of a tooth.json, and no role variant.
    _ws.Engine = new EngineOptions("server", WorkspaceHarness.Platform) { LegacyRoleVariants = true };
    _ws.Restart();
    _ws.AddTag("example.com/lib", "1.0.0", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/lib", "1.0.0"),
    });

    // Act
    await _ws.Service.Install(["example.com/lib"], _options);

    // Assert: no marker is written.
    Assert.Null(ReadFrom(Assert.Single((await _ws.Lock()).Packages)));
  }

  [Fact]
  public async Task Install_LipTomlX_ReplacesAToothJsonClientVariantInPlace() {
    // Arrange
    await _ws.Service.Install([$"{X}#client"], _options);

    // Act
    IReadOnlyList<PlannedPackage> plan = await _ws.Service.Plan(false, [X], _options);
    await _ws.Service.Install([X], _options);

    // Assert: rule 3.
    Assert.Equal(
        [($"{X}#client", "1.0.0", PlannedAction.Uninstall, true),
          (X, "2.0.0", PlannedAction.Install, false)],
        plan.Select(p => (p.Identity, p.Version, p.Action, p.FromToothJson)));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal([(X, "2.0.0", true)], lockFile.Packages.Select(p => (p.Identity, p.Version, p.Explicit)));
    Assert.False(_ws.Exists("x/client.dll"));
  }

  [Fact]
  public async Task Install_ToothJsonClientVariant_ReplacesALipTomlXInPlace() {
    // Arrange
    await _ws.Service.Install([X], _options);

    // Act
    await _ws.Service.Install([$"{X}#client"], _options);

    // Assert
    LockFile lockFile = await _ws.Lock();
    Assert.Equal(
        [($"{X}#client", "1.0.0", true)],
        lockFile.Packages.Select(p => (p.Identity, p.Version, p.Explicit)));
  }

  [Fact]
  public async Task Install_ToothJsonModNeedingTheOtherBuild_FailsAsARoleBuildClash() {
    // Arrange: X 2.0.0 from a lip.toml is installed; the mod needs a release below it, which
    // only the tooth.json "X#client" 1.0.0 is.
    await _ws.Service.Install([X], _options);
    AddMod("<2.0.0");

    // Act
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => _ws.Service.Install([Mod], _options));

    // Assert: rule 2.
    Assert.True(ex.RoleBuildClash, ex.Message);
    Assert.Contains("two builds of one package", ex.Message);
  }

  [Fact]
  public async Task Install_ClientVariantThatTheLipTomlReleaseHasNot_FailsTyped() {
    // Arrange
    _ws.AddTag("example.com/y", "1.0.0", new() {
      ["lip.toml"] = ClientToml("example.com/y", "1.0.0"),
    });

    // Act
    RoleVariantException ex = await Assert.ThrowsAsync<RoleVariantException>(
        () => _ws.Service.Install(["example.com/y#client"], _options));

    // Assert
    Assert.Equal(RoleVariantFailure.ClientVariantNotInPackageFile, ex.Failure);
    Assert.Equal(Lip.Sdk.ErrorCodes.PkgClientVariantInToml, ex.Code);
  }

  [Fact]
  public async Task Update_ToothJsonReleaseWithClientBuildInClientVariant_FailsTyped() {
    // Arrange: Z 1.0.0 from a lip.toml is installed; Z 2.0.0 is a tooth.json whose client
    // build is in "client".
    const string Z = "example.com/z";
    _ws.AddTag(Z, "1.0.0", new() { ["lip.toml"] = ClientToml(Z, "1.0.0") });
    await _ws.Service.Install([Z], _options);
    _ws.AddTag(Z, "2.0.0", new() {
      ["tooth.json"] = $$"""
          {
            "format_version": 3, "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
            "tooth": "{{Z}}", "version": "2.0.0",
            "variants": [
              { "label": "", "assets": [ { "type": "self",
                "placements": [ { "type": "file", "src": "file.dll", "dest": "z/server.dll" } ] } ] },
              { "label": "client", "assets": [ { "type": "self",
                "placements": [ { "type": "file", "src": "file.dll", "dest": "z/client.dll" } ] } ] }
            ]
          }
          """,
      ["file.dll"] = "z 2.0.0",
    });
    _ws.Restart();

    // Act
    RoleVariantException ex = await Assert.ThrowsAsync<RoleVariantException>(
        () => _ws.Service.Update([Z], _options));

    // Assert
    Assert.Equal(RoleVariantFailure.ClientBuildInRoleVariant, ex.Failure);
    Assert.Contains($"Request '{Z}#client' instead", ex.Message);
  }

  /// Removes the marker from every package of the state file, as a program without role
  /// variants writes it.
  private void StripMarkers() {
    string path = _ws.LockPath;
    System.Text.Json.Nodes.JsonNode state =
        System.Text.Json.Nodes.JsonNode.Parse(_ws.Fs.File.ReadAllText(path))!;
    foreach (System.Text.Json.Nodes.JsonNode? package in state["packages"]!.AsArray()) {
      package!["manifest"]!.AsObject().Remove(Marker);
    }

    _ws.Fs.File.WriteAllText(path, state.ToJsonString());
  }

  [Fact]
  public async Task Install_UnmarkedToothJsonClientVariant_IsReadFromItsArchive_AndReplaced() {
    // Arrange: the package file of the installed "X#client" is shaped like one derived from a
    // tooth.json, so its archive tells (rule 4).
    await _ws.Service.Install([$"{X}#client"], _options);
    StripMarkers();
    _ws.Restart();

    // Act
    await _ws.Service.Install([X], _options);

    // Assert
    Assert.Equal([(X, "2.0.0", "lip.toml")],
        (await _ws.Lock()).Packages.Select(p => (p.Identity, p.Version, ReadFrom(p))));
  }

  [Fact]
  public async Task Install_NoDependencies_ReplacesInPlaceToo() {
    // Arrange
    await _ws.Service.Install([$"{X}#client"], _options);

    // Act
    await _ws.Service.Install([X], _options with { NoDependencies = true });

    // Assert
    Assert.Equal([(X, "2.0.0", true)],
        (await _ws.Lock()).Packages.Select(p => (p.Identity, p.Version, p.Explicit)));
  }

  [Fact]
  public async Task Install_NoDependencies_KeepsAReplacedPackageThatALipTomlPackageNeeds() {
    // Arrange: a package read from a lip.toml needs "X#client" as it is written.
    await _ws.Service.Install([$"{X}#client"], _options);
    _ws.AddTag("example.com/n", "1.0.0", new() {
      ["lip.toml"] = ClientToml("example.com/n", "1.0.0", $$"""
          "deps": { "{{X}}#client": ">=1.0.0" }
          """),
    });
    await _ws.Service.Install(["example.com/n"], _options);

    // Act
    await _ws.Service.Install([X], _options with { NoDependencies = true });

    // Assert: rule 3 makes it a dependency package, which stays as N needs it.
    Assert.Equal(
        [("example.com/n", true), (X, true), ($"{X}#client", false)],
        (await _ws.Lock()).Packages.Select(p => (p.Identity, p.Explicit))
            .OrderBy(p => p.Identity, StringComparer.Ordinal));
  }

  [Fact]
  public async Task Plan_ClientStateOfAnotherPlatform_IsReadForThatPlatform() {
    // Arrange: an instance whose state file records another platform than the engine gives
    // (protocol/lip-workspace.7.scd, "Workspaces of the client").
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "client", "platform": "android-arm64", "packages": [] }
        """);

    // Act
    IReadOnlyList<PlannedPackage> plan = await _ws.Service.Plan(false, [], _options);

    // Assert
    Assert.Empty(plan);
  }

  [Fact]
  public async Task Install_Other_KeepsAnInstalledToothJsonModOnX_AndMarksWhatItRead() {
    // Arrange: the installed mod depends on "X#client", which rule 1 satisfies with X; without
    // markers, the mod's archive tells that it was read from a tooth.json.
    AddMod(">=1.0.0");
    await _ws.Service.Install([Mod], _options);
    StripMarkers();
    _ws.AddTag("example.com/lib", "1.0.0", new() {
      ["lip.toml"] = ClientToml("example.com/lib", "1.0.0"),
    });
    _ws.Restart();

    // Act
    await _ws.Service.Install(["example.com/lib"], _options);

    // Assert: X, whose origin the operation did not need, stays without a marker.
    Assert.Equal(
        [("example.com/lib", "1.0.0", "lip.toml"), (Mod, "1.0.0", "tooth.json"), (X, "2.0.0", null)],
        (await _ws.Lock()).Packages.Select(p => (p.Identity, p.Version, ReadFrom(p)))
            .OrderBy(p => p.Identity, StringComparer.Ordinal));
  }

  [Fact]
  public async Task Plan_MarkOnly_IsAMarkEntry() {
    // Arrange: X installed as a dependency of the mod, then requested.
    AddMod(">=1.0.0");
    await _ws.Service.Install([Mod], _options);

    // Act
    IReadOnlyList<PlannedPackage> plan = await _ws.Service.Plan(false, [X], _options);

    // Assert
    Assert.Equal([(X, "2.0.0", PlannedAction.Mark, false)],
        plan.Select(p => (p.Identity, p.Version, p.Action, p.FromToothJson)));
  }
}
