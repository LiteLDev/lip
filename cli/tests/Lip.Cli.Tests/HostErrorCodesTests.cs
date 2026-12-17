using Lip.Cli.Host;
using Lip.Sdk;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PackageFile;

namespace Lip.Cli.Tests;

/// The codes of lip itself beside those of the SDK (lip-sdk(3), "Errors").
public class HostErrorCodesTests {
  [Fact]
  public void Of_ServerRunning_IsTheCodeOfLip() {
    Assert.Equal("ERR_PKG_SERVER_RUNNING", HostErrorCodes.Of(new ServerRunningException("m")));
  }

  [Fact]
  public void Of_OtherLipException_IsItsCode() {
    Assert.Equal(
        "ERR_CANNOT_ASK",
        HostErrorCodes.Of(new CannotAskException("m", HostErrorCodes.CannotAsk)));
    Assert.Equal(
        ErrorCodes.PkgInvalidState, HostErrorCodes.Of(new LockFormatException("m")));
  }

  [Fact]
  public void Of_OtherException_IsNone() {
    Assert.Null(HostErrorCodes.Of(new InvalidOperationException("m")));
  }
}
