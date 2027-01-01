using System.Runtime.CompilerServices;
using Lip.Cli.Host;
using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Cli.Tests;

/// The tests run as outside mainland China wherever they run, so that lip sends the GitHub
/// requests directly unless a test says otherwise (LipEnvironment.TimeZone). The
/// parts of the SDK that they use without a LipClient have the environment of the process.
internal static class TestRegion {
  [ModuleInitializer]
  internal static void OutsideMainlandChina() {
    Environment.SetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA", "0");
    HostContext.Default ??= Invocation.Process.Environment.ForSdk;
  }
}
