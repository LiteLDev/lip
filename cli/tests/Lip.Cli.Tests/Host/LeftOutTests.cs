using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk;
using Lip.Sdk.Engine;
using Moq;

namespace Lip.Cli.Tests.Host;

/// lip names the packages that a setup leaves out and asks the user whether to uninstall them,
/// from Engine.PlanSetupAsync (prot/lip-setup.1.scd, "Setting up";
/// prot/lip-sdk.3.scd, "Workspace setup").
public class LeftOutTests {
  private static readonly SetupPlan _leftOut = new([], ["example.com/alpha"]);

  private readonly Mock<IUserInteraction> _ui = new();
  private readonly LipWorkspace _client;

  public LeftOutTests() {
    _ui.Setup(u => u.PrintWarning(It.IsAny<string>())).Returns(Task.CompletedTask);
    _client = LipClients.Create(new MockFileSystem(), _ui.Object, workspace: "/ws");
  }

  [Fact]
  public async Task ConfirmLeftOut_Yes_NamesThemAndGoesOn() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("yes");

    // Act
    await LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut));

    // Assert
    _ui.Verify(u => u.PrintWarning(It.Is<string>(m => m.Contains("example.com/alpha"))), Times.Once);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task ConfirmLeftOut_NotYes_Fails() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("no");

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut)));
    Assert.Contains("did not confirm", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_CannotAsk_FailsNamingThem() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no terminal"));

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut)));
    Assert.Contains("lip uninstall example.com/alpha", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_NoneLeftOutOrDryRunFails_AsksNothing() {
    // Act
    await LipClients.ConfirmLeftOutAsync(
        _client, () => Task.FromResult(new SetupPlan([], [])));
    await LipClients.ConfirmLeftOutAsync(
        _client, () => throw new LipException(ErrorCodes.PkgOperationFailed, "fails"));

    // Assert
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }
}
