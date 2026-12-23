using System.Text.Json;
using Lip.Sdk.Ids;
using Lip.Sdk.Mcmod;

using DependencyKey = Lip.Sdk.Ids.InternalDependencyKey;

namespace Lip.Sdk.Tests.Acceptance;

// REQ-PKG-002
/// How a key of deps is classified (D3′ of the SDK alignment; protocol/lip-package.7.scd,
/// "Dependency kinds"; protocol/lip.toml.5.scd, "Keys"): fake (any key starting with '@'), short
/// (no '/', for github.com/LiteLDev/&lt;key&gt;), virtual (minecraft, bds;
/// VirtualDependencyTests) and normal.
/// Observed through the requests that a dry run of lip install makes.
public sealed class DependencyKindTests : IDisposable {
  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public DependencyKindTests() {
    _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));
    _ws.AddGame("1.21.0");
  }

  public void Dispose() => _net.Dispose();

  private Task<OperationResult> PlanPackageNeeding(Dictionary<string, string> deps) =>
      _ws.Client.Install(
          [_ws.AddPackage("pkg", "example.com/pack", JsonSerializer.Serialize(deps))],
          dryRun: true,
          cancellationToken: TestContext.Current.CancellationToken);

  /// @modpack is fake: it marks the package as a modpack, which names its game, and is never
  /// resolved. Readers accept the game written as bds.
  [Fact]
  public async Task Fake_Modpack_IsNeverResolved() {
    // Act
    OperationResult result = await PlanPackageNeeding(new() {
      ["@modpack"] = "*",
      ["github.com/LiteLDev/bds"] = "1.21.0",
    });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor("@modpack");
  }

  /// Writers write the game of a modpack as minecraft (D3), which readers accept.
  [Theory]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task Fake_ModpackForMinecraft_IsNeverResolved(string game) {
    // Act
    OperationResult result = await PlanPackageNeeding(new() {
      ["@modpack"] = "*",
      [game] = "1.21.0",
    });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor("@modpack");
  }

  private void AssertNoRequestFor(string key) {
    Assert.DoesNotContain(_net.Urls, url => url.Contains(key, StringComparison.Ordinal)
        || url.Contains(Uri.EscapeDataString(key), StringComparison.Ordinal));
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }

  /// A defined fake dependency, @modpack or @library, has the value "*" only.
  [Theory]
  [InlineData("@modpack", "1.0.0")]
  [InlineData("@library", "1")]
  public async Task Fake_DefinedWithAnotherValue_IsNotValid(string key, string range) {
    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => PlanPackageNeeding(new() { [key] = range }));
    AssertNoRequestFor(key);
  }

  /// @library marks a prerequisite library; it does not change resolution.
  [Fact]
  public async Task Fake_Library_IsAMarkerOnly() {
    // Act
    OperationResult result = await PlanPackageNeeding(new() { ["@library"] = "*" });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor("@library");
  }

  /// Any other key that starts with '@' is ignored, whatever its value.
  [Theory]
  [InlineData("@other", "*")]
  [InlineData("@future", "1.0.0")]
  public async Task Fake_UnknownKey_IsIgnored(string key, string range) {
    // Act
    OperationResult result = await PlanPackageNeeding(new() { [key] = range });

    // Assert
    Assert.True(result.Changes);
    AssertNoRequestFor(key);
  }

  /// A key without '/' stands for github.com/LiteLDev/&lt;key&gt;, its variant kept: the package
  /// is looked for there, wherever its versions come from (D5), and nowhere else.
  [Theory]
  [InlineData("SomeMod", "github.com/LiteLDev/SomeMod")]
  [InlineData("SomeMod#client", "github.com/LiteLDev/SomeMod")]
  public async Task Short_Key_IsTheLiteLDevRepositoryOfThatName(string key, string id) {
    // Act: the package does not exist on the test network.
    await Record.ExceptionAsync(() => PlanPackageNeeding(new() { [key] = "*" }));

    // Assert
    Assert.True(_net.Contacted(id), string.Join("\n", _net.Requests));
    Assert.All(_net.Urls, url => Assert.Contains(id, url, StringComparison.OrdinalIgnoreCase));
  }

  /// Any other key is normal: it is resolved from the version tags of its repository, not from
  /// the catalogue.
  [Fact]
  public async Task Normal_Key_IsResolvedFromItsRepository() {
    // Act
    await Record.ExceptionAsync(() => PlanPackageNeeding(new() { ["example.com/lib"] = "*" }));

    // Assert
    Assert.NotEmpty(await _net.VersionListings("example.com/lib"));
    Assert.DoesNotContain(
        _net.Urls, url => url.StartsWith(RecordingNetwork.Mods, StringComparison.Ordinal));
  }

  /// How the SDK classifies keys (protocol/lip-sdk.3.scd, "ids"): an unknown @ key is of the kind
  /// ignored; the game, by either name, is virtual, its canonical form
  /// github.com/LiteLDev/minecraft[#build].
  [Theory]
  [InlineData("@foo", DependencyKind.Ignored, null)]
  [InlineData("@Modpack", DependencyKind.Ignored, null)]
  [InlineData("@modpack", DependencyKind.Fake, null)]
  [InlineData("@library", DependencyKind.Fake, null)]
  [InlineData("minecraft", DependencyKind.Virtual, "github.com/LiteLDev/minecraft")]
  [InlineData("bds", DependencyKind.Virtual, "github.com/LiteLDev/minecraft")]
  [InlineData("bds#linux", DependencyKind.Virtual, "github.com/LiteLDev/minecraft#linux")]
  [InlineData(
      "github.com/LiteLDev/bds#windows", DependencyKind.Virtual,
      "github.com/LiteLDev/minecraft#windows")]
  [InlineData("minecraft#linux", DependencyKind.Virtual, "github.com/LiteLDev/minecraft#linux")]
  internal void Classify_Key_HasItsKindAndCanonicalForm(
      string key, DependencyKind kind, string? canonical) {
    // Act
    DependencyKey classified = DependencyKinds.Classify(key);

    // Assert
    Assert.Equal(kind, classified.Kind);
    if (canonical is not null) {
      Assert.Equal(canonical, classified.Canonical);
      Assert.True(classified.IsGame);
      Assert.Equal(
          key.Contains("bds", StringComparison.OrdinalIgnoreCase), classified.IsLegacyAlias);
    }
  }
}
