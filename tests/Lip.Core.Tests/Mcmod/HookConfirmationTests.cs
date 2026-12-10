using Lip.Core.Infrastructure;
using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Install;
using Moq;

namespace Lip.Core.Tests.Mcmod;

/// The hook commands of a package run only when the user lets them (protocol/lip-workspace.md,
/// "Confirming hook commands").
public class HookConfirmationTests {
  private readonly WorkspaceHarness _ws = new(withGame: true);

  /// Writes the local package a.zip: example.com/a at the version, with a pre_install and a
  /// pre_uninstall hook command, and a self asset.
  private void AddA(string version = "1.0.0", string preInstall = "a-pre") =>
      _ws.AddZip("a.zip", new() {
        ["lip.toml"] = WorkspaceHarness.LipToml("example.com/a", version,
            $$""" "hooks": { "pre_install": ["{{preInstall}}"], "pre_uninstall": ["a-un"] }, """
            + WorkspaceHarness.SelfAsset("a.txt", "a.txt")),
        ["a.txt"] = version,
      });

  private void Answer(string? answer) =>
      _ws.Ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync(answer!);

  private void VerifyRan(string command, Times times) =>
      _ws.CommandRunner.Verify(
          r => r.Run(command, It.IsAny<string>(), It.IsAny<string>()), times);

  private async Task<string?> Recorded() =>
      (await _ws.Lock()).Packages.Single(p => p.Id == "example.com/a").HooksConfirmed;

  [Fact]
  public void HooksHash_IsTheSha256OfTheJcsText() {
    Hooks hooks = new() { PreInstall = ["echo \"hi\"\n"], PostUninstall = ["x"] };

    // {"post_install":[],"post_uninstall":["x"],"pre_install":["echo \"hi\"\n"],"pre_uninstall":[]}
    string expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(
            "{\"post_install\":[],\"post_uninstall\":[\"x\"],\"pre_install\":[\"echo \\\"hi\\\"\\n\"],"
            + "\"pre_uninstall\":[]}")));
    Assert.Equal(expected, HooksHash.Of(hooks));
  }

  [Fact]
  public async Task Install_FirstTime_AsksAndRecordsTheHash() {
    AddA();
    Answer("yes");

    await _ws.Service.Install(["a.zip"], new OperationOptions());

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
    VerifyRan("a-pre", Times.Once());
    Assert.Equal(
        HooksHash.Of(new Hooks { PreInstall = ["a-pre"], PreUninstall = ["a-un"] }),
        await Recorded());
  }

  [Fact]
  public async Task Install_Declined_RunsNoHookAndRecordsNothing() {
    AddA();
    Answer("no");

    await _ws.Service.Install(["a.zip"], new OperationOptions());

    VerifyRan("a-pre", Times.Never());
    Assert.True(_ws.Exists("a.txt"));
    Assert.Null(await Recorded());
  }

  [Fact]
  public async Task Update_SameHooks_DoesNotAskAgain_ChangedHooks_Asks() {
    AddA();
    Answer("yes");
    await _ws.Service.Install(["a.zip"], new OperationOptions());

    AddA("1.1.0");
    await _ws.Service.Update(["a.zip"], new OperationOptions());
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);

    AddA("1.2.0", preInstall: "a-pre-2");
    await _ws.Service.Update(["a.zip"], new OperationOptions());
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Exactly(2));
    VerifyRan("a-pre-2", Times.Once());
  }

  [Fact]
  public async Task Install_Yes_DoesNotAsk() {
    AddA();

    await _ws.Service.Install(["a.zip"], new OperationOptions(AssumeYes: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Once());
    Assert.NotNull(await Recorded());
  }

  [Fact]
  public async Task Install_CannotAsk_RunsThem() {
    AddA();
    _ws.Ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no tty"));

    await _ws.Service.Install(["a.zip"], new OperationOptions());

    VerifyRan("a-pre", Times.Once());
  }

  [Fact]
  public async Task NoHooks_RunsNoHookCommand_NotEvenOnUninstall() {
    AddA();

    await _ws.Service.Install(["a.zip"], new OperationOptions(NoHooks: true));
    await _ws.Service.Uninstall(["example.com/a"], new OperationOptions(NoHooks: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Never());
    VerifyRan("a-un", Times.Never());
  }

  [Fact]
  public async Task Uninstall_OfConfirmedHooks_DoesNotAsk() {
    AddA();
    Answer("yes");
    await _ws.Service.Install(["a.zip"], new OperationOptions());

    await _ws.Service.Uninstall(["example.com/a"], new OperationOptions());

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
    VerifyRan("a-un", Times.Once());
  }

  [Fact]
  public async Task DryRun_AsksNothing_AndRunsNothing() {
    AddA();

    await _ws.Service.Install(["a.zip"], new OperationOptions(DryRun: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Never());
    Assert.Contains(_ws.Infos, i => i.Contains("a-pre", StringComparison.Ordinal));
  }
}
