using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Host;
using Lip.Sdk;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Moq;

namespace Lip.Cli.Tests.Host;

/// lip names the packages that a setup leaves out and asks the user whether to uninstall them,
/// from the dry run of the command (prot/lip-setup.1.scd, "Setting up";
/// prot/lip-sdk.3.scd, "Packages that an operation uninstalls").
public class LeftOutTests {
  private static readonly OperationResult _leftOut = OperationResult.Changed with {
    LeftOut = new LeftOutPackages(
        "the game 1.20.0 with LeviLamina 1.0.0", ["Alpha 1.0.0"], ["example.com/alpha"]),
  };

  private readonly Mock<IUserInteraction> _ui = new();
  private readonly LipClient _client;

  public LeftOutTests() {
    _ui.Setup(u => u.PrintWarning(It.IsAny<string>())).Returns(Task.CompletedTask);
    _client = LipClients.Create(new MockFileSystem(), _ui.Object, workspace: "/ws");
  }

  [Fact]
  public async Task ConfirmLeftOut_Yes_NamesThemAndGoesOn() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("yes");
    IUserInteraction? shown = null;

    // Act
    await LipClients.ConfirmLeftOut(_client, client => {
      shown = client.UserInteraction;
      return Task.FromResult(_leftOut);
    });

    // Assert: the dry run shows nothing; lip names the packages before asking.
    Assert.IsType<SilentUserInteraction>(shown);
    _ui.Verify(u => u.PrintWarning(It.Is<string>(m => m.Contains("Alpha 1.0.0"))), Times.Once);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task ConfirmLeftOut_NotYes_Fails() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("no");

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOut(_client, _ => Task.FromResult(_leftOut)));
    Assert.Contains("did not confirm", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_CannotAsk_FailsNamingThem() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no terminal"));

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOut(_client, _ => Task.FromResult(_leftOut)));
    Assert.Contains("lip uninstall example.com/alpha", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_NoneLeftOutOrDryRunFails_AsksNothing() {
    // Act
    await LipClients.ConfirmLeftOut(_client, _ => Task.FromResult(OperationResult.Changed));
    await LipClients.ConfirmLeftOut(
        _client, _ => throw new LipException(ErrorCodes.PkgOperationFailed, "fails"));

    // Assert
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }
}
