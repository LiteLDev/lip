using System.Text.Json;
using Lip.Sdk.Internal.Entities;

namespace Lip.Sdk.Tests.Entities;

// REQ-PKG-001
/// Package ids (protocol/lip-package.7.scd, "Package ids"), verified against
/// tests/sdk/conformance/package-id/cases.json.
public class PackageIdConformanceTests {
  private static TheoryData<string> Cases(string member) {
    TheoryData<string> data = [];
    using JsonDocument fixture = Conformance.Json("package-id", "cases.json");
    foreach (JsonElement item in fixture.RootElement.GetProperty(member).EnumerateArray()) {
      data.Add(item.GetString()!);
    }
    return data;
  }

  public static TheoryData<string> ValidCases() => Cases("valid");

  public static TheoryData<string> InvalidCases() => Cases("invalid");

  [Theory]
  [MemberData(nameof(ValidCases))]
  public void Constructor_ValidId_CreatesInstance(string id) {
    // Act
    PackageId packageId = new(id, "");

    // Assert
    Assert.Equal(id, packageId.Path);
  }

  [Theory]
  [MemberData(nameof(InvalidCases))]
  public void Constructor_InvalidId_ThrowsFormatException(string id) {
    // Act & Assert
    Assert.Throws<FormatException>(() => new PackageId(id, ""));
  }
}
