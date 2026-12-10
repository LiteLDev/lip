using System.Runtime.CompilerServices;

namespace Lip.Core.RegressionTests;

/// The tests run as outside mainland China wherever they run, so that lip sends the GitHub
/// requests directly unless a test says otherwise (Lip.Core.Infrastructure.MainlandChina).
internal static class TestRegion {
  [ModuleInitializer]
  internal static void OutsideMainlandChina() =>
      Environment.SetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA", "0");
}
