using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using System.Text.Json;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Tools;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Json;

namespace Lip.Cli.Tests.Tui;

/// The Tools page of the interface, driven by the keys of a fake terminal.
public sealed class ToolsPageTests {
  /// A tooth.json of format 3 whose variant names no platform, so that lip pkg migrate asks.
  private const string Tooth = """
      {
        "format_version": 3,
        "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
        "tooth": "github.com/test/tool",
        "version": "1.0.0",
        "variants": [
          { "assets": [ { "type": "self", "placements": [
            { "type": "file", "src": "tool.exe", "dest": "tool.exe" } ] } ] }
        ]
      }
      """;

  /// A directory that is not the current directory of the file system of the harness.
  private static readonly string _package =
      OperatingSystem.IsWindows() ? @"C:\packages\tool" : "/packages/tool";

  private static string InRoot(string name) => Path.Join(TuiHarness.DefaultRoot, name);

  [Theory]
  [InlineData(Language.En, "Develop Tools")]
  [InlineData(Language.ZhHans, "开发工具")]
  [InlineData(Language.ZhHant, "開發工具")]
  public async Task Page_IsReachedFromTheSidebar_AndShowsItsTitle(Language language, string title) {
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { Language = language });

    await tui.GoTo(PageId.Tools);

    Assert.Equal(title, tui.Text(() => ToolsText.Title));
    Assert.Contains($"─ {title} ─", tui.Screen);
  }

  [Theory]
  [InlineData(Language.En, "Create lip.toml", "Found", "None")]
  [InlineData(Language.ZhHans, "创建 lip.toml", "已存在", "不存在")]
  [InlineData(Language.ZhHant, "建立 lip.toml", "已存在", "不存在")]
  public async Task Page_ListsTheActions_TheSelectedOne_AndTheFilesOfTheWorkspace(
      Language language, string init, string found, string none) {
    MockFileSystem fs = new();
    fs.AddFile(InRoot("tooth.json"), new MockFileData(Tooth));
    using TuiHarness tui = TuiHarness.Start(
        new TuiHarnessOptions { Language = language, FileSystem = fs });

    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(found);

    string screen = tui.Screen;
    Assert.Contains(init, screen);
    Assert.Contains(ToolsText.Migrate, screen);
    Assert.Contains(ToolsText.InitAbout, screen);
    Assert.Contains(TuiHarness.DefaultRoot, screen);
    Assert.Matches($@"lip\.toml\s+{none}", screen);
    Assert.Matches($@"tooth\.json\s+{found}", screen);
    Assert.Contains($"↑↓ {CommonText.HintMove.Text}", screen);
    Assert.Contains($"Enter {CommonText.HintSelect.Text}", screen);
    await Frames(tui, "tools");

    // ↓ selects the next action, whose sentence the details area then shows.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(ToolsText.MigrateAbout);
    Assert.DoesNotContain(ToolsText.InitAbout, tui.Screen);

    // lip pkg init, lip pkg migrate and lip pkg export are the actions: ↓ from the last wraps
    // to the first.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(ToolsText.ExportAbout);
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(ToolsText.InitAbout);
  }

  [Fact]
  public async Task Letters_DoNothing() {
    using TuiHarness tui = TuiHarness.Start();
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Missing);
    string before = tui.Screen;

    tui.Type("cmpvi");
    await tui.Settle();

    Assert.Equal(before, tui.Screen);
  }

  [Fact]
  public async Task Migrate_AsksInTheInterface_AndReplacesToothJson() {
    MockFileSystem fs = new();
    fs.AddFile(InRoot("tooth.json"), new MockFileData(Tooth));
    using TuiHarness tui = TuiHarness.Start(
        new TuiHarnessOptions { Language = Language.ZhHans, FileSystem = fs });
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Found);

    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(CommonText.Question);
    tui.Type("win-x64");
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor(ToolsText.Migrated);
    await Frames(tui, "tools-migrate-result");
    Assert.Contains("github.com/test/tool", fs.File.ReadAllText(InRoot("lip.toml")));
    Assert.False(fs.File.Exists(InRoot("tooth.json")));
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone(ToolsText.Migrated);
    Assert.Matches($@"lip\.toml\s+{ToolsText.Found}", tui.Screen);
    Assert.Matches($@"tooth\.json\s+{ToolsText.Missing}", tui.Screen);
  }

  [Theory]
  [InlineData(Language.En, "There is no tooth.json here.")]
  [InlineData(Language.ZhHans, "这里没有 tooth.json。")]
  [InlineData(Language.ZhHant, "這裡沒有 tooth.json。")]
  public async Task Migrate_WithoutToothJson_IsDisabledWithTheReason_UntilTheFileIsThere(
      Language language, string reason) {
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { Language = language });
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Missing);
    Assert.DoesNotContain(reason, tui.Screen);

    // The action is disabled: the reason is below its sentence, and Enter does nothing.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(reason);
    Assert.Equal(reason, ToolsText.NoFile("tooth.json"));
    Assert.Contains(ToolsText.MigrateAbout, tui.Screen);
    tui.Press(ConsoleKey.Enter);
    await tui.Settle();
    Assert.Contains(reason, tui.Screen);
    Assert.False(tui.Fs.File.Exists(InRoot("lip.toml")));

    // The file is written outside the interface: the action can be chosen.
    tui.Fs.File.WriteAllText(InRoot("tooth.json"), Tooth);
    await tui.WaitUntilGone(reason);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(CommonText.Question);
  }

  [Fact]
  public async Task Migrate_LipTomlExists_IsDisabledWithTheReason() {
    MockFileSystem fs = new();
    fs.AddFile(InRoot("lip.toml"), new MockFileData("mine"));
    fs.AddFile(InRoot("tooth.json"), new MockFileData(Tooth));
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { FileSystem = fs });
    await tui.GoTo(PageId.Tools);

    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(ToolsText.MigrateAbout);
    await tui.WaitFor(ToolsText.Exists("lip.toml"));
    tui.Press(ConsoleKey.Enter);
    await tui.Settle();

    Assert.DoesNotContain(CommonText.Question, tui.Screen);
    Assert.Equal("mine", fs.File.ReadAllText(InRoot("lip.toml")));
    Assert.True(fs.File.Exists(InRoot("tooth.json")));
  }

  [Fact]
  public async Task AnotherWorkspace_ShowsItsFiles() {
    MockFileSystem fs = new();
    fs.AddFile(InRoot("lip.toml"), new MockFileData("format = 4"));
    fs.AddDirectory(_package);
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { FileSystem = fs });
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Found);

    await tui.Invoke(() => tui.Context.AddWorkspace(_package, out _));

    await tui.WaitUntilGone(ToolsText.Found);
    await tui.WaitFor(ToolsText.Missing);
    Assert.Contains(_package, tui.Screen);
  }

  /// A workspace that lip set up a server in, with a world and a mod folder of its own.
  private static MockFileSystem ServerWorkspace() {
    MockFileSystem fs = new();
    fs.AddFile(InRoot(".lip/state.json"), new MockFileData(TuiHarness.StateWithGame));
    fs.AddFile(InRoot("worlds/Bedrock level/level.dat"), new MockFileData("level"));
    fs.AddFile(InRoot("mods/Hand/Hand.dll"), new MockFileData("hand"));
    return fs;
  }

  /// Goes to lip pkg export on the Tools page, and carries it out.
  private static async Task OpenExport(TuiHarness tui) {
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Missing);
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(ToolsText.ExportAbout);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    await tui.WaitFor("github.com/LiteLDev/minecraft#windows 1.21.0");
  }

  /// In the save dialog, saves under the name that it suggests in the folder that it shows.
  private static async Task SaveAsSuggested(TuiHarness tui, string fileName, string? frame = null) {
    await tui.WaitFor($"─ {ToolsText.SaveTitle} ─");
    await tui.WaitUntilGone(PathPickerText.Reading);
    await tui.WaitFor($"{PathPickerText.FileName}  {fileName}");
    if (frame is not null) {
      await Frames(tui, frame);
    }

    tui.Press(ConsoleKey.Tab);
    tui.Press(ConsoleKey.Enter);
  }

  /// The lip.toml in the modpack archive at path, as JSON.
  private static JsonElement PackageFile(MockFileSystem fs, string path) {
    using Stream stream = fs.File.OpenRead(path);
    using ZipArchive zip = new(stream, ZipArchiveMode.Read);
    using StreamReader reader = new(zip.GetEntry("lip.toml")!.Open());
    using JsonDocument document = TomlJson.Parse(reader.ReadToEnd());
    return document.RootElement.Clone();
  }

  [Theory]
  [InlineData(Language.En)]
  [InlineData(Language.ZhHans)]
  [InlineData(Language.ZhHant)]
  public async Task Export_ShowsWhatIsShared_ThenWritesTheModpackWhereChosen(Language language) {
    MockFileSystem fs = ServerWorkspace();
    using TuiHarness tui = TuiHarness.Start(
        new TuiHarnessOptions { Language = language, FileSystem = fs });
    await OpenExport(tui);

    // What the dry run shares, by group.
    string screen = tui.Screen;
    Assert.Contains(ToolsText.Group(ToolsText.Pinned, 1), screen);
    Assert.Contains(ToolsText.Group(ToolsText.Worlds, 1), screen);
    Assert.Contains($"worlds/Bedrock level/  {ToolsText.Files(1)}", screen);
    Assert.Contains($"mods/Hand/  {ToolsText.Files(1)}", screen);
    Assert.Contains(ToolsText.Group(ToolsText.ConfigFiles, 0), screen);
    Assert.Contains($"[ {ToolsText.SaveAs} ] [ {CommonText.Cancel} ]", screen);
    Assert.Matches($@"{ToolsText.Version}\s+1\.0\.0", screen);
    await Frames(tui, "tools-export");

    // Another version, and no worlds.
    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Backspace, "1.0.0".Length);
    tui.Type("two");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(ToolsText.NotAVersion);
    tui.Press(ConsoleKey.Backspace, "two".Length);
    tui.Type("2.0.0");
    await tui.WaitUntilGone(ToolsText.NotAVersion);
    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Spacebar);
    await tui.WaitUntilGone("worlds/Bedrock level/");
    Assert.Contains(ToolsText.Group(ToolsText.Worlds, 0), tui.Screen);
    tui.Press(ConsoleKey.Enter);

    await SaveAsSuggested(tui, "ws-2.0.0.mcmodpack", "tools-export-save");
    string path = InRoot("ws-2.0.0.mcmodpack");
    await tui.WaitFor(ToolsText.Exported(path));
    await Frames(tui, "tools-export-result");

    // The archive pins the game exactly, as lip pkg export does.
    JsonElement package = PackageFile(fs, path);
    Assert.Equal("modpack.local/ws", package.GetProperty("id").GetString());
    Assert.Equal("2.0.0", package.GetProperty("version").GetString());
    JsonElement entry = package.GetProperty("variants").GetProperty("")[0];
    Assert.Equal("1.21.0", entry.GetProperty("deps").GetProperty("github.com/LiteLDev/minecraft#windows").GetString());
    Assert.DoesNotContain("mcworld", entry.GetRawText());
    Assert.Contains("files/", entry.GetRawText());
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone(ToolsText.Exported(path));
  }

  [Fact]
  public async Task Export_Cancelled_WritesNothing() {
    MockFileSystem fs = ServerWorkspace();
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { FileSystem = fs });

    // Esc in what is shared.
    await OpenExport(tui);
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone($"─ {ToolsText.ExportTitle} ─");

    // Cancel, the last button.
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    tui.Press(ConsoleKey.UpArrow);
    tui.Press(ConsoleKey.RightArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone($"─ {ToolsText.ExportTitle} ─");

    // Esc in the save dialog.
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.SaveTitle} ─");
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone($"─ {ToolsText.SaveTitle} ─");
    await tui.Settle();

    Assert.Empty(fs.Directory.GetFiles(TuiHarness.DefaultRoot, "*.mcmodpack", SearchOption.AllDirectories));
    Assert.DoesNotContain(ToolsText.Exported(InRoot("ws-1.0.0.mcmodpack")), tui.Screen);
  }

  [Fact]
  public async Task Export_FileExists_AsksBeforeOverwriting() {
    MockFileSystem fs = ServerWorkspace();
    string path = InRoot("ws-1.0.0.mcmodpack");
    fs.AddFile(path, new MockFileData("old"));
    using TuiHarness tui = TuiHarness.Start(
        new TuiHarnessOptions { Language = Language.ZhHant, FileSystem = fs });

    // Not overwritten: the file stays as it was.
    await OpenExport(tui);
    tui.Press(ConsoleKey.Enter);
    await SaveAsSuggested(tui, "ws-1.0.0.mcmodpack");
    await tui.WaitFor(ToolsText.Replace("ws-1.0.0.mcmodpack"));
    Assert.Contains($"[ {CommonText.Overwrite} ] [ {CommonText.Cancel} ]", tui.Screen);
    await Frames(tui, "tools-export-overwrite");
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone(ToolsText.Replace("ws-1.0.0.mcmodpack"));
    await tui.Settle();
    Assert.Equal("old", fs.File.ReadAllText(path));

    // An export that fails leaves the file as it was.
    string journal = InRoot(".lip/journal");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    tui.Press(ConsoleKey.Enter);
    await SaveAsSuggested(tui, "ws-1.0.0.mcmodpack");
    await tui.WaitFor(ToolsText.Replace("ws-1.0.0.mcmodpack"));
    fs.AddFile(journal, new MockFileData(""));
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("interrupted");
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone("interrupted");
    Assert.Equal("old", fs.File.ReadAllText(path));
    fs.File.Delete(journal);

    // Overwritten.
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    tui.Press(ConsoleKey.Enter);
    await SaveAsSuggested(tui, "ws-1.0.0.mcmodpack");
    await tui.WaitFor(ToolsText.Replace("ws-1.0.0.mcmodpack"));
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(ToolsText.Exported(path));
    Assert.Equal(
        [path], fs.Directory.GetFiles(TuiHarness.DefaultRoot, "*", SearchOption.TopDirectoryOnly));
    Assert.Equal(
        "1.21.0",
        PackageFile(fs, path).GetProperty("variants").GetProperty("")[0].GetProperty("deps")
            .GetProperty("github.com/LiteLDev/minecraft#windows").GetString());
  }

  [Theory]
  [InlineData(Language.En, "This workspace has no server yet.")]
  [InlineData(Language.ZhHans, "这个工作区还没有服务器。")]
  [InlineData(Language.ZhHant, "這個工作區還沒有伺服器。")]
  public async Task Export_WithoutServer_IsDisabledWithTheReason(Language language, string reason) {
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { Language = language });
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Missing);

    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(reason);
    Assert.Equal(reason, ToolsText.NoServer);
    Assert.Contains(ToolsText.ExportAbout, tui.Screen);
    await Frames(tui, "tools-export-disabled");
    tui.Press(ConsoleKey.Enter);
    await tui.Settle();
    Assert.DoesNotContain($"─ {ToolsText.ExportTitle} ─", tui.Screen);

    // lip sets the server up outside the interface: the action can be chosen.
    tui.Fs.AddFile(InRoot(".lip/state.json"), new MockFileData(TuiHarness.StateWithGame));
    await tui.WaitUntilGone(reason);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
  }

  /// Writes the frame at 120×36 and at 60×16 for visual review, when LIP_TUI_DUMP is set.
  private static async Task Frames(TuiHarness tui, string name) {
    if (Environment.GetEnvironmentVariable("LIP_TUI_DUMP") is not { Length: > 0 }) {
      return;
    }

    await tui.Settle();
    tui.Snapshot(name);
    tui.Resize(60, 16);
    await tui.WaitFor(_ => tui.Terminal.Width == 60 && tui.App.ScreenText.Split('\n').Length == 16);
    await tui.Settle();
    tui.Snapshot(name);
    tui.Resize(120, 36);
    await tui.WaitFor(_ => tui.App.ScreenText.Split('\n').Length == 36);
    await tui.Settle();
  }
}
