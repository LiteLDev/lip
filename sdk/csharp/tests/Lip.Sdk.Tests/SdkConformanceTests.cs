using System.Text.Json;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Json;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Tests;

// REQ-SDK-001, INV-SDK-001
/// The error codes and the progress record of the SDK (lip-sdk(3), "Errors" and "Progress"),
/// verified against tests/sdk/conformance/sdk/errors.json and tests/sdk/conformance/sdk/progress.json.
public class SdkConformanceTests {
  private static string[] Strings(JsonElement array) =>
      [.. array.EnumerateArray().Select(e => e.GetString()!)];

  private static string[] DeclaredCodes() =>
      [.. typeof(ErrorCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!)];

  [Fact]
  public void ErrorCodes_AreExactlyTheCodesOfTheFixture() {
    using JsonDocument fixture = Conformance.Json("sdk", "errors.json");
    string[] codes = [
      .. fixture.RootElement.GetProperty("codes").EnumerateArray()
          .Select(c => c.GetProperty("code").GetString()!),
    ];

    // REQ-SDK-001, INV-SDK-001: the public constants are the entire canonical table.
    Assert.Equal(codes.Length, codes.Distinct().Count());
    Assert.Equal(codes, DeclaredCodes());
  }

  [Fact]
  public void ErrorCodes_HoldTheFallbackAndNoRetiredSpelling() {
    using JsonDocument fixture = Conformance.Json("sdk", "errors.json");
    string[] declared = DeclaredCodes();

    // REQ-SDK-001, INV-SDK-001
    Assert.Equal(
        ErrorCodes.PkgOperationFailed, fixture.RootElement.GetProperty("fallback").GetString());
    foreach (JsonProperty retired in fixture.RootElement.GetProperty("retired").EnumerateObject()) {
      Assert.DoesNotContain(retired.Name, declared);
      Assert.Contains(retired.Value.GetString()!, declared);
    }
  }

  [Fact]
  public void Exceptions_ReportOnlyCodesOfTheFixture() {
    using JsonDocument fixture = Conformance.Json("sdk", "errors.json");
    HashSet<string> codes = [
      .. fixture.RootElement.GetProperty("codes").EnumerateArray()
          .Select(c => c.GetProperty("code").GetString()!),
    ];
    LipException[] exceptions = [
      new WorkspaceBusyException("m"),
      new LockFormatException("m"),
      new PackageFormatException("m"),
      new NewerPackageFormatException("m"),
      new TomlFormatException("m"),
      new DependencyResolutionException("m"),
      new McmodInstallException("m"),
      new McmodInstallException("m", code: ErrorCodes.PkgUnsupportedAsset),
      new GitProtocolException("m"),
      new ArchiveUnavailableException("m"),
      new ArchiveUnavailableException("m", new PackageFormatException("n")),
      new CannotAskException("m"),
      new CommandFailedException("m"),
    ];

    foreach (LipException exception in exceptions) {
      Assert.Contains(exception.Code, codes);
    }
  }

  [Fact]
  public void Progress_Json_HasExactlyTheFieldsOfTheFixture() {
    using JsonDocument fixture = Conformance.Json("sdk", "progress.json");
    Progress progress = new(
        "a", ProgressStage.Download, "p", ProgressUnit.Bytes, 1, 2, false);

    using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(progress));

    // INV-SDK-001
    Assert.Equal(
        Strings(fixture.RootElement.GetProperty("fields")),
        json.RootElement.EnumerateObject().Select(p => p.Name));
  }

  [Fact]
  public void ProgressStages_AreExactlyTheStagesOfTheFixture() {
    using JsonDocument fixture = Conformance.Json("sdk", "progress.json");

    // INV-SDK-001
    Assert.Equal(
        Strings(fixture.RootElement.GetProperty("stages")),
        Enum.GetValues<ProgressStage>().Select(s => JsonSerializer.Serialize(s).Trim('"')));
  }

  [Fact]
  public void ProgressUnits_AreExactlyTheUnitsOfTheFixture() {
    using JsonDocument fixture = Conformance.Json("sdk", "progress.json");

    // INV-SDK-001
    Assert.Equal(
        Strings(fixture.RootElement.GetProperty("units")),
        Enum.GetValues<ProgressUnit>().Select(u => JsonSerializer.Serialize(u).Trim('"')));
  }

  [Fact]
  public void ProgressStageUnits_NameStagesAndUnitsOfTheSdk() {
    using JsonDocument fixture = Conformance.Json("sdk", "progress.json");
    HashSet<string> stages = [
      .. Enum.GetValues<ProgressStage>().Select(s => JsonSerializer.Serialize(s).Trim('"')),
    ];
    HashSet<string> units = [
      .. Enum.GetValues<ProgressUnit>().Select(u => JsonSerializer.Serialize(u).Trim('"')),
    ];
    List<string> mapped = [];

    foreach (JsonProperty stage in fixture.RootElement.GetProperty("stageUnits").EnumerateObject()) {
      Assert.Contains(stage.Name, stages);
      Assert.All(Strings(stage.Value), unit => Assert.Contains(unit, units));
      mapped.Add(stage.Name);
    }

    Assert.Equal(stages.Order(), mapped.Order());
    // The SDK reports downloads in bytes (FileDownloader).
    Assert.Contains(
        "bytes", Strings(fixture.RootElement.GetProperty("stageUnits").GetProperty("download")));
  }

  [Theory]
  [InlineData(0, false, 0)]
  [InlineData(0, true, 100)]
  public void Progress_UnknownTotal_IsThatOfTheFixture(long current, bool done, double percentage) {
    using JsonDocument fixture = Conformance.Json("sdk", "progress.json");
    long unknown = fixture.RootElement.GetProperty("unknownTotal").GetInt64();
    Progress progress = new(
        "a", ProgressStage.Task, null, ProgressUnit.Packages, current, unknown, done);

    Assert.Equal(percentage, progress.Percentage);
  }
}
