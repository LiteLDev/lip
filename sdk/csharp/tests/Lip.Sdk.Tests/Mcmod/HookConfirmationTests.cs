using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Install;
using Moq;

namespace Lip.Sdk.Tests.Mcmod;

/// The hook commands of a package run only when the user lets them (protocol/lip-workspace.7.scd,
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
          r => r.Run(command, It.IsAny<string>()), times);

  private async Task<string?> Recorded() =>
      (await _ws.Lock()).Packages.Single(p => p.Id == "example.com/a").HooksConfirmed;

  [Fact]
  public void HooksHash_IsTheSha256OfTheJcsText() {
    EntryHooks hooks = new() { PreInstall = ["echo \"hi\"\n"], PostUninstall = ["x"] };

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

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
    VerifyRan("a-pre", Times.Once());
    Assert.Equal(
        HooksHash.Of(new EntryHooks { PreInstall = ["a-pre"], PreUninstall = ["a-un"] }),
        await Recorded());
  }

  [Fact]
  public async Task Install_Declined_RunsNoHookAndRecordsNothing() {
    AddA();
    Answer("no");

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    VerifyRan("a-pre", Times.Never());
    Assert.True(_ws.Exists("a.txt"));
    Assert.Null(await Recorded());
  }

  [Fact]
  public async Task Update_SameHooks_DoesNotAskAgain_ChangedHooks_Asks() {
    AddA();
    Answer("yes");
    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    AddA("1.1.0");
    await _ws.Service.Update(["a.zip"], new McmodOperationOptions());
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);

    AddA("1.2.0", preInstall: "a-pre-2");
    await _ws.Service.Update(["a.zip"], new McmodOperationOptions());
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Exactly(2));
    VerifyRan("a-pre-2", Times.Once());
  }

  [Fact]
  public async Task Install_Yes_DoesNotAsk() {
    // The host is told -y, as lip tells its confirmer.
    AddA();
    _ws.Confirmer.AssumeYes = true;

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(AssumeYes: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Once());
    Assert.NotNull(await Recorded());
  }

  [Fact]
  public async Task Install_CannotAsk_RunsThem() {
    AddA();
    _ws.Ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no tty"));

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    VerifyRan("a-pre", Times.Once());
  }

  [Fact]
  public async Task NoHooks_RunsNoHookCommand_NotEvenOnUninstall() {
    AddA();

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(IgnoreScripts: true));
    await _ws.Service.Uninstall(["example.com/a"], new McmodOperationOptions(IgnoreScripts: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Never());
    VerifyRan("a-un", Times.Never());
  }

  [Fact]
  public async Task Uninstall_OfConfirmedHooks_DoesNotAsk() {
    AddA();
    Answer("yes");
    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    await _ws.Service.Uninstall(["example.com/a"], new McmodOperationOptions());

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
    VerifyRan("a-un", Times.Once());
  }

  [Fact]
  public async Task DryRun_AsksNothing_AndRunsNothing() {
    AddA();

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(DryRun: true));

    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    VerifyRan("a-pre", Times.Never());
    Assert.Contains(_ws.Infos, i => i.Contains("a-pre", StringComparison.Ordinal));
  }

  // With the confirmer of a host (protocol/lip-sdk.3.scd, "Host interfaces"): it is asked whenever the
  // operation runs hook commands, before the journal (protocol/lip-workspace.7.scd, "Carrying out an
  // operation", steps 3 and 4).
  private Mock<IConfirmer> UseConfirmer(bool answer, List<string>? events = null) {
    Mock<IConfirmer> confirmer = new();
    confirmer
        .Setup(c => c.ConfirmHooksAsync(
            It.IsAny<IReadOnlyList<HookConfirmation>>(), It.IsAny<CancellationToken>()))
        .Callback(() => events?.Add(
            "confirm" + (_ws.Fs.File.Exists(_ws.JournalPath) ? " with journal" : "")))
        .ReturnsAsync(answer);
    _ws.Confirmer.Hooks = confirmer.Object;
    _ws.Restart();
    return confirmer;
  }

  [Fact]
  public async Task Confirmer_FirstInstall_IsAskedAboutThePackageBeforeTheJournal() {
    AddA();
    List<string> events = [];
    Mock<IConfirmer> confirmer = UseConfirmer(true, events);
    _ws.CommandRunner.Setup(r => r.Run("a-pre", It.IsAny<string>()))
        .Callback(() => events.Add("a-pre"))
        .Returns(Task.CompletedTask);

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    confirmer.Verify(c => c.ConfirmHooksAsync(
        It.Is<IReadOnlyList<HookConfirmation>>(l => l.Count == 1
            && l[0].Identity == "example.com/a" && l[0].Version == "1.0.0" && !l[0].Uninstall
            && l[0].Commands.SequenceEqual(new[] { "pre_install: a-pre", "pre_uninstall: a-un" })),
        It.IsAny<CancellationToken>()), Times.Once);
    _ws.Ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
    Assert.Equal(["confirm", "a-pre"], events);
    Assert.NotNull(await Recorded());
  }

  [Fact]
  public async Task Confirmer_ConfirmedHooks_IsAskedWithNoPackage() {
    AddA();
    Mock<IConfirmer> confirmer = UseConfirmer(true);
    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    await _ws.Service.Uninstall(["example.com/a"], new McmodOperationOptions());

    confirmer.Verify(c => c.ConfirmHooksAsync(
        It.Is<IReadOnlyList<HookConfirmation>>(l => l.Count == 0), It.IsAny<CancellationToken>()),
        Times.Once);
    VerifyRan("a-un", Times.Once());
  }

  [Fact]
  public async Task Confirmer_Yes_IsStillAsked_AndTheHooksRun() {
    AddA();
    Mock<IConfirmer> confirmer = UseConfirmer(false);

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(AssumeYes: true));

    confirmer.Verify(c => c.ConfirmHooksAsync(
        It.Is<IReadOnlyList<HookConfirmation>>(l => l.Count == 1), It.IsAny<CancellationToken>()),
        Times.Once);
    VerifyRan("a-pre", Times.Once());
  }

  [Fact]
  public async Task Confirmer_Declined_RunsNoHook() {
    AddA();
    UseConfirmer(false);

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions());

    VerifyRan("a-pre", Times.Never());
    Assert.True(_ws.Exists("a.txt"));
    Assert.Null(await Recorded());
  }

  [Fact]
  public async Task Confirmer_DeclinedForChangedHooks_ConfirmedOnesStillRun() {
    // The host is asked once, about b, whose hook commands changed; declining it leaves the hooks
    // of a, confirmed before, to run (so lip prepares the system whatever the answer).
    void AddB(string version, string preInstall) =>
        _ws.AddZip("b.zip", new() {
          ["lip.toml"] = WorkspaceHarness.LipToml("example.com/b", version,
              $$""" "hooks": { "pre_install": ["{{preInstall}}"] }, """
              + WorkspaceHarness.SelfAsset("b.txt", "b.txt")),
          ["b.txt"] = version,
        });
    AddA();
    AddB("1.0.0", "b-pre");
    Mock<IConfirmer> confirmer = UseConfirmer(true);
    await _ws.Service.Install(["a.zip", "b.zip"], new McmodOperationOptions());
    AddA("1.1.0");
    AddB("1.1.0", "b-pre-2");
    confirmer.Reset();
    confirmer
        .Setup(c => c.ConfirmHooksAsync(
            It.IsAny<IReadOnlyList<HookConfirmation>>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(false);

    await _ws.Service.Update(["a.zip", "b.zip"], new McmodOperationOptions());

    confirmer.Verify(c => c.ConfirmHooksAsync(
        It.Is<IReadOnlyList<HookConfirmation>>(
            l => l.Count == 1 && l[0].Identity == "example.com/b"),
        It.IsAny<CancellationToken>()), Times.Once);
    VerifyRan("a-pre", Times.Exactly(2));
    VerifyRan("b-pre-2", Times.Never());
  }

  [Fact]
  public async Task Confirmer_NoHooksOrDryRun_IsNotAsked() {
    AddA();
    Mock<IConfirmer> confirmer = UseConfirmer(true);

    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(DryRun: true));
    await _ws.Service.Install(["a.zip"], new McmodOperationOptions(IgnoreScripts: true));

    confirmer.VerifyNoOtherCalls();
  }

  [Fact]
  public async Task Confirmer_Fails_IsAnEarlyFailure() {
    // A failure of the host, such as preparing the system, is thrown as it is, and changes
    // nothing (protocol/lip-workspace.7.scd, "Atomicity", rule 1).
    AddA();
    InvalidOperationException failure = new("no Wine");
    Mock<IConfirmer> confirmer = new();
    confirmer
        .Setup(c => c.ConfirmHooksAsync(
            It.IsAny<IReadOnlyList<HookConfirmation>>(), It.IsAny<CancellationToken>()))
        .ThrowsAsync(failure);
    _ws.Confirmer.Hooks = confirmer.Object;
    _ws.Restart();
    string state = _ws.Fs.File.ReadAllText(_ws.Path(".lip/state.json"));

    Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["a.zip"], new McmodOperationOptions())));

    Assert.False(_ws.Exists("a.txt"));
    Assert.False(_ws.Fs.File.Exists(_ws.JournalPath));
    Assert.Equal(state, _ws.Fs.File.ReadAllText(_ws.Path(".lip/state.json")));
    VerifyRan("a-pre", Times.Never());
  }
}
