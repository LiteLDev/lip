using System.Runtime.CompilerServices;
using Lip.Cli.Host;
using Lip.Sdk.Host;

namespace Lip.Cli.Tests;

/// The tests run as outside mainland China wherever they run, so that lip sends the GitHub
/// requests directly unless a test says otherwise (Lip.Sdk.Infrastructure.MainlandChina). The SDK
/// reads the environment of the process, as lip makes it do (LipClients.Initialize).
internal static class TestRegion {
  [ModuleInitializer]
  internal static void OutsideMainlandChina() {
    Environment.SetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA", "0");
    HostEnvironment.Default ??= Invocation.Process.Environment;
  }
}
