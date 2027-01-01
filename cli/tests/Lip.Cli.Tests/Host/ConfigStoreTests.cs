using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tests.Tui;
using Moq;

namespace Lip.Cli.Tests.Host;

/// The configuration of lip (protocol/config.toml.5.scd, config.schema.toml), as lip
/// reads and changes it, and the migration of liprc.json
/// (protocol/lip-compatibility.7.scd, "liprc.json").
public class ConfigStoreTests {
  // In the config directory (protocol/lip-userspace.7.scd, "Directories"), which is not the
  // application data folder of .NET on macOS.
  private static string GetConfigPath() =>
      Path.Combine(LipDirectories.Config, "config.toml");

  private static string GetLiprcPath() =>
      Path.Combine(LipDirectories.Config, "liprc.json");

  private const string _liprcJson = """
      {
        "format_version": 3,
        "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
        "github_proxy": "https://proxy.com",
        "go_module_proxy": "https://goproxy.cn"
      }
      """;

  private static async Task<IDictionary<string, string?>> Listed(ConfigStore store, Scope scope) =>
      (await store.ListAsync(scope)).ToDictionary(setting => setting.Key, setting => setting.Value);

  private static (MockFileSystem Fs, Mock<IUserInteraction> Ui, ConfigStore Service) Create(
      Dictionary<string, MockFileData> files) {
    MockFileSystem fs = new(files);
    Mock<IUserInteraction> ui = new();
    return (fs, ui, Open(fs, ui.Object));
  }

  private static ConfigStore Open(
      MockFileSystem fs, IUserInteraction ui, string? workspace = null, bool dryRun = false) =>
      new(fs, ui, LipDirectories.Config, workspace) { DryRun = dryRun };

  [Fact]
  public async Task List_FileNotExists_ReturnsDefaultWithoutSaving() {
    // Arrange
    string configPath = GetConfigPath();
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [Path.Combine(Path.GetDirectoryName(configPath)!, "placeholder.txt")] = new(""),
    });

    // Act
    var result = await Listed(service, Scope.User);

    // Assert
    Assert.Null(result["github_proxy"]);
    Assert.False(fs.File.Exists(configPath));
  }

  [Fact]
  public async Task Get_ValidFile_ReturnsConfig() {
    // Arrange
    (_, _, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\ngithub_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("https://proxy.com", result);
  }

  /// protocol/config.toml.5.scd: a config.toml that is not valid against config.schema.toml, which
  /// requires "format": 4, means every key has its default.
  [Theory]
  [InlineData("")]
  [InlineData("github_proxy = \"https://proxy.com\"\n")]
  [InlineData("format = 3\ngithub_proxy = \"https://proxy.com\"\n")]
  [InlineData("format = \"4\"\ngithub_proxy = \"https://proxy.com\"\n")]
  [InlineData("format = 4\ngithub_proxy = 5\n")]
  [InlineData("format = 4\ngithub_proxy = [\"unclosed\"\n")]
  [InlineData("format = 4\nformat = 4\n")]
  [InlineData("[[format]]\n")]
  // config.schema.toml: github_proxy is empty or an http or https URL with a host.
  [InlineData("format = 4\ngithub_proxy = \"example.com/mirror\"\n")]
  [InlineData("format = 4\ngithub_proxy = \"https://example.com/a b\"\n")]
  [InlineData("format = 4\ngithub_proxy = \"socks5://127.0.0.1:1080\"\n")]
  public async Task Get_InvalidFile_PrintsErrorAndReturnsDefault(string toml) {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new(toml),
    });

    // Act
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Null(result);
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task Get_FormatWithoutKeys_ReturnsDefault() {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\n"),
    });

    // Act
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Null(result);
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Set_CreatesTomlFileWithFormatAndConfig() {
    // Arrange
    string configPath = GetConfigPath();
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [Path.Combine(Path.GetDirectoryName(configPath)!, "placeholder.txt")] = new(""),
    });

    // Act
    await service.SetAsync(Scope.User, "github_proxy", "https://new.com", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\ngithub_proxy = \"https://new.com\"\n", fs.File.ReadAllText(configPath));
    Assert.Equal("https://new.com", await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
  }

  /// config.schema.toml: github_proxy is an http or https URL with a host, so another value would
  /// make config.toml invalid.
  [Theory]
  [InlineData("true")]
  [InlineData("1.0")]
  [InlineData("example.com/mirror")]
  [InlineData("/home/user/mirror")]
  [InlineData(@"C:\mirror")]
  [InlineData("https://example.com/a b")]
  [InlineData("https://example.com/\"x\"")]
  [InlineData("socks5://127.0.0.1:1080")]
  [InlineData("https://")]
  public async Task Set_NotAnHttpUrl_FailsAndChangesNothing(string value) {
    // Arrange
    string configPath = GetConfigPath();
    const string original = "format = 4\ngithub_proxy = \"https://proxy.com\"\n";
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [configPath] = new(original),
    });

    // Act & Assert
    await Assert.ThrowsAsync<LipException>(() => service.SetAsync(Scope.User, "github_proxy", value, TestContext.Current.CancellationToken));
    Assert.Equal(original, fs.File.ReadAllText(configPath));
  }

  [Theory]
  [InlineData("https://example.com/")]
  [InlineData("http://127.0.0.1:8080/github/")]
  [InlineData("https://user:t0k%20en@example.com/a?b=c#d")]
  public async Task Set_HttpUrl_ReadsBackAsTheString(string value) {
    // Arrange
    (_, _, ConfigStore service) = Create([]);

    // Act
    await service.SetAsync(Scope.User, "github_proxy", value, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(value, await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Delete_SetKey_RemovesItFromFileAndKeepsFormat() {
    // Arrange
    string configPath = GetConfigPath();
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [configPath] = new("format = 4\ngithub_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    await service.DeleteAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\n", fs.File.ReadAllText(configPath));
    Assert.Null(await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
  }

  /// protocol/config.toml.5.scd: the file is written atomically, through a .tmp file in the config
  /// directory that is renamed over it.
  [Fact]
  public async Task Set_ExistingFile_ReplacesItLeavingNoOtherFile() {
    // Arrange
    string configPath = GetConfigPath();
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [configPath] = new("format = 4\ngithub_proxy = \"https://old.com\"\n"),
    });

    // Act
    await service.SetAsync(Scope.User, "github_proxy", "https://new.com", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\ngithub_proxy = \"https://new.com\"\n", fs.File.ReadAllText(configPath));
    Assert.Equal([configPath], fs.Directory.GetFiles(Path.GetDirectoryName(configPath)!));
  }

  [Fact]
  public async Task Get_GoModuleProxyKey_ThrowsNamingTheValidKey() {
    // Arrange
    (_, _, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\ngo_module_proxy = \"https://goproxy.cn\"\n"),
    });

    // Act & Assert
    LipException ex =
        await Assert.ThrowsAsync<LipException>(() => service.GetAsync(Scope.User, "go_module_proxy", TestContext.Current.CancellationToken));
    Assert.Contains("'go_module_proxy' is not a key of the user configuration", ex.Message);
    Assert.Contains("github_proxy", ex.Message);
  }

  [Fact]
  public async Task Get_UnknownTomlKey_IsIgnored() {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new(
          "format = 4\ngo_module_proxy = \"https://goproxy.cn\"\ngithub_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("https://proxy.com", result);
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  /// protocol/config.toml.5.scd: keys that are not configuration keys are ignored, whatever their
  /// value.
  [Theory]
  [InlineData("foo = { a = 1 }\n")]
  [InlineData("foo = [1, 2]\n")]
  public async Task Get_UnknownTomlKeyWithNonScalarValue_IsIgnored(string unknown) {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\n" + unknown + "github_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("https://proxy.com", result);
    Assert.Equal("https://proxy.com", await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task GetGithubProxy_FileNotExists_ReturnsNull() {
    // Arrange
    (_, _, ConfigStore service) = Create([]);

    // Act & Assert
    Assert.Null(await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
  }

  // language (protocol/config.toml.5.scd, "User configuration").

  [Theory]
  [InlineData("en")]
  [InlineData("zh-Hans")]
  [InlineData("zh-Hant")]
  public async Task Language_Set_IsWrittenBesideGithubProxyAndReadBack(string language) {
    // Arrange
    (MockFileSystem fs, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\ngithub_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    await service.SetAsync(Scope.User, "language", language, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(
        $"format = 4\ngithub_proxy = \"https://proxy.com\"\nlanguage = \"{language}\"\n",
        fs.File.ReadAllText(GetConfigPath()));
    Assert.Equal(language, await service.GetAsync(Scope.User, "language", TestContext.Current.CancellationToken));
    Assert.Equal(
        new Dictionary<string, string?> {
          ["github_proxy"] = "https://proxy.com",
          ["language"] = language,
          ["run_hooks"] = "true",
        },
        await Listed(service, Scope.User));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  /// run_hooks is a TOML boolean, true by default (protocol/config.toml.5.scd).
  [Fact]
  public async Task RunHooks_IsABooleanDefaultTrue() {
    (MockFileSystem fs, Mock<IUserInteraction> ui, ConfigStore service) = Create([]);
    Assert.Equal("true", await service.GetAsync(Scope.User, "run_hooks", TestContext.Current.CancellationToken));

    await service.SetAsync(Scope.User, "run_hooks", "false", TestContext.Current.CancellationToken);
    Assert.Equal("format = 4\nrun_hooks = false\n", fs.File.ReadAllText(GetConfigPath()));
    Assert.Equal("false", await service.GetAsync(Scope.User, "run_hooks", TestContext.Current.CancellationToken));

    await service.SetAsync(Scope.User, "run_hooks", "true", TestContext.Current.CancellationToken);
    Assert.Equal("format = 4\n", fs.File.ReadAllText(GetConfigPath()));
    await Assert.ThrowsAsync<LipException>(() => service.SetAsync(Scope.User, "run_hooks", "no", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task RunHooks_AsAString_MakesTheFileInvalid() {
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\nrun_hooks = \"false\"\n"),
    });

    Assert.Equal("true", await service.GetAsync(Scope.User, "run_hooks", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task Language_NotSetOrDeleted_HasNoValue() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create([]);

    // Act & Assert
    Assert.Null(await service.GetAsync(Scope.User, "language", TestContext.Current.CancellationToken));
    Assert.Null((await Listed(service, Scope.User))["language"]);
    await service.SetAsync(Scope.User, "language", "zh-Hans", TestContext.Current.CancellationToken);
    await service.DeleteAsync(Scope.User, "language", TestContext.Current.CancellationToken);
    Assert.Null(await service.GetAsync(Scope.User, "language", TestContext.Current.CancellationToken));
    Assert.Equal("format = 4\n", fs.File.ReadAllText(GetConfigPath()));
  }

  [Theory]
  [InlineData("zh")]
  [InlineData("zh-CN")]
  [InlineData("EN")]
  [InlineData("")]
  public async Task Language_SetToWhatIsNotALanguage_FailsAndChangesNothing(string value) {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create([]);

    // Act & Assert
    LipException ex =
        await Assert.ThrowsAsync<LipException>(() => service.SetAsync(Scope.User, "language", value, TestContext.Current.CancellationToken));
    Assert.Contains("en, zh-Hans or zh-Hant", ex.Message);
    Assert.Equal(ErrorCodes.PkgInvalidArgument, ex.Code);
    Assert.Contains("en, zh-Hans or zh-Hant", ex.Message);
    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  /// A file with a language that is not one is invalid against the schema: every key is absent.
  [Fact]
  public async Task Language_InvalidInTheFile_MakesTheFileInvalid() {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new(
          "format = 4\ngithub_proxy = \"https://proxy.com\"\nlanguage = \"fr\"\n"),
    });

    // Act & Assert
    Assert.Null(await service.GetAsync(Scope.User, "language", TestContext.Current.CancellationToken));
    Assert.Null(await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintError(It.Is<string>(m => m.Contains("language"))), Times.AtLeastOnce);
  }

  [Fact]
  public async Task Set_UnknownKey_ThrowsAndWritesNothing() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create([]);

    // Act & Assert
    await Assert.ThrowsAsync<LipException>(() => service.SetAsync(Scope.User, "go_module_proxy", "x", TestContext.Current.CancellationToken));
    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  // liprc.json (protocol/lip-compatibility.7.scd, "liprc.json")

  [Fact]
  public async Task List_LiprcJson_WritesConfigTomlAndDeletesIt() {
    // Arrange
    (MockFileSystem fs, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(_liprcJson),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Equal("https://proxy.com", result["github_proxy"]);
    Assert.False(result.ContainsKey("go_module_proxy"));
    Assert.False(fs.File.Exists(GetLiprcPath()));
    Assert.Equal(
        "format = 4\ngithub_proxy = \"https://proxy.com\"\n", fs.File.ReadAllText(GetConfigPath()));
    Assert.Equal([GetConfigPath()], fs.Directory.GetFiles(Path.GetDirectoryName(GetConfigPath())!));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task List_LiprcJsonWithoutFormatVersion_WritesConfigTomlAndDeletesIt() {
    // Arrange: lip before February 2026 wrote liprc.json without format_version and format_uuid.
    (MockFileSystem fs, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new("""
          {
            "cache": "C:/lip-cache",
            "github_proxy": "https://proxy.com",
            "go_module_proxy": "https://goproxy.io"
          }
          """),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Equal("https://proxy.com", result["github_proxy"]);
    Assert.False(fs.File.Exists(GetLiprcPath()));
    Assert.Equal(
        "format = 4\ngithub_proxy = \"https://proxy.com\"\n", fs.File.ReadAllText(GetConfigPath()));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Theory]
  [InlineData("""{ "format_version": 3 }""")]
  [InlineData("""{ "format_version": 3, "github_proxy": 5 }""")]
  [InlineData("""{ "format_version": 3, "github_proxy": null }""")]
  [InlineData("""{}""")]
  [InlineData("""{ "cache": "C:/cache", "go_module_proxy": "https://goproxy.io" }""")]
  public async Task List_LiprcJsonWithoutStringGithubProxy_WritesFormatOnly(string json) {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(json),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Null(result["github_proxy"]);
    Assert.False(fs.File.Exists(GetLiprcPath()));
    Assert.Equal("format = 4\n", fs.File.ReadAllText(GetConfigPath()));
  }

  [Theory]
  [InlineData("not json")]
  [InlineData("[]")]
  [InlineData("""{ "format_version": 2, "github_proxy": "https://proxy.com" }""")]
  [InlineData("""{ "format_version": "3", "github_proxy": "https://proxy.com" }""")]
  [InlineData("""{ "format_version": null, "github_proxy": "https://proxy.com" }""")]
  public async Task List_LiprcJsonNotOfFormat3_KeepsItAndReturnsDefault(string json) {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(json),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Null(result["github_proxy"]);
    Assert.Equal(json, fs.File.ReadAllText(GetLiprcPath()));
    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  [Theory]
  [InlineData("format = 4\ngithub_proxy = \"https://toml.com\"\n", "https://toml.com")]
  [InlineData("github_proxy = \"https://toml.com\"\n", null)]
  public async Task List_ConfigTomlAndLiprcJson_ReadsConfigTomlAndKeepsLiprc(
      string toml, string? expected) {
    // Arrange: liprc.json is read only when there is no config.toml, even an invalid one.
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new(toml),
      [GetLiprcPath()] = new(_liprcJson),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Equal(expected, result["github_proxy"]);
    Assert.Equal(_liprcJson, fs.File.ReadAllText(GetLiprcPath()));
    Assert.Equal(toml, fs.File.ReadAllText(GetConfigPath()));
  }

  /// A dry run reads liprc.json the same way, but writes no config.toml and keeps it.
  [Theory]
  [InlineData(_liprcJson, "https://proxy.com")]
  [InlineData("""{ "github_proxy": "https://proxy.com" }""", "https://proxy.com")]
  [InlineData("""{ "format_version": 3 }""", null)]
  [InlineData("""{ "format_version": 2, "github_proxy": "https://proxy.com" }""", null)]
  public async Task GetGithubProxy_DryRunWithLiprcJson_ReadsItAndChangesNothing(
      string json, string? expected) {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(json),
    });

    // Act
    string? result = await Open(fs, Mock.Of<IUserInteraction>(), dryRun: true)
        .GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(expected, result);
    Assert.Equal(json, fs.File.ReadAllText(GetLiprcPath()));
    Assert.Equal([GetLiprcPath()], fs.Directory.GetFiles(Path.GetDirectoryName(GetLiprcPath())!));
  }

  [Fact]
  public async Task GetGithubProxy_DryRunThenNot_MigratesOnlyTheSecondTime() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(_liprcJson),
    });

    // Act
    string? dryRun = await Open(fs, Mock.Of<IUserInteraction>(), dryRun: true)
        .GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);
    bool keptByDryRun = fs.File.Exists(GetLiprcPath());
    string? result = await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("https://proxy.com", dryRun);
    Assert.True(keptByDryRun);
    Assert.Equal("https://proxy.com", result);
    Assert.False(fs.File.Exists(GetLiprcPath()));
    Assert.Equal(
        "format = 4\ngithub_proxy = \"https://proxy.com\"\n", fs.File.ReadAllText(GetConfigPath()));
  }

  [Fact]
  public async Task Set_LiprcJson_MigratesItThenSets() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new(_liprcJson),
    });

    // Act
    await service.SetAsync(Scope.User, "github_proxy", "https://new.com", TestContext.Current.CancellationToken);

    // Assert
    Assert.False(fs.File.Exists(GetLiprcPath()));
    Assert.Equal("format = 4\ngithub_proxy = \"https://new.com\"\n", fs.File.ReadAllText(GetConfigPath()));
  }

  // An empty github_proxy (protocol/config.toml.5.scd, "User configuration").

  /// An empty github_proxy is configured: it is written, and read back as "", not as no value.
  [Fact]
  public async Task Set_EmptyGithubProxy_WritesItAndReadsItBackAsEmpty() {
    // Arrange
    (MockFileSystem fs, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\ngithub_proxy = \"https://proxy.com\"\n"),
    });

    // Act
    await service.SetAsync(Scope.User, "github_proxy", "", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\ngithub_proxy = \"\"\n", fs.File.ReadAllText(GetConfigPath()));
    Assert.Equal("", await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
    Assert.Equal("", (await Listed(service, Scope.User))["github_proxy"]);
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Delete_EmptyGithubProxy_RemovesItSoThatItHasNoValue() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetConfigPath()] = new("format = 4\ngithub_proxy = \"\"\n"),
    });

    // Act
    await service.DeleteAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\n", fs.File.ReadAllText(GetConfigPath()));
    Assert.Null(await service.GetAsync(Scope.User, "github_proxy", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task List_LiprcJsonWithEmptyGithubProxy_MigratesItAsEmpty() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new("""{ "format_version": 3, "github_proxy": "" }"""),
    });

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.User);

    // Assert
    Assert.Equal("", result["github_proxy"]);
    Assert.Equal("format = 4\ngithub_proxy = \"\"\n", fs.File.ReadAllText(GetConfigPath()));
  }

  // The workspace configuration, .lip/config.toml (protocol/config.toml.5.scd, "Workspace
  // configuration").

  private static readonly string _workspace = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";

  private static readonly string _workspaceConfigPath =
      Path.Join(_workspace, ".lip", "config.toml");

  private static (MockFileSystem Fs, Mock<IUserInteraction> Ui, ConfigStore Service)
      CreateInWorkspace(Dictionary<string, MockFileData> files) {
    MockFileSystem fs = new(files, _workspace);
    Mock<IUserInteraction> ui = new();
    return (fs, ui, Open(fs, ui.Object, _workspace));
  }

  [Fact]
  public async Task Workspace_NoFile_RestartIsNeverAndNothingIsWritten() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = CreateInWorkspace([]);

    // Act
    IDictionary<string, string?> result = await Listed(service, Scope.Workspace);

    // Assert
    Assert.Equal(new Dictionary<string, string?> { ["restart"] = "never" }, result);
    Assert.Equal("never", await service.GetAsync(Scope.Workspace, "restart", TestContext.Current.CancellationToken));
    Assert.False(fs.Directory.Exists(Path.Join(_workspace, ".lip")));
  }

  [Fact]
  public async Task Workspace_Set_WritesLipConfigTomlAtomically() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = CreateInWorkspace([]);

    // Act
    await service.SetAsync(Scope.Workspace, "restart", "on-failure", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(
        "format = 4\nrestart = \"on-failure\"\n", fs.File.ReadAllText(_workspaceConfigPath));
    Assert.Equal([_workspaceConfigPath], fs.Directory.GetFiles(Path.Join(_workspace, ".lip")));
    Assert.Equal("on-failure", await service.GetAsync(Scope.Workspace, "restart", TestContext.Current.CancellationToken));
    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  /// The keys at their default are not written.
  [Fact]
  public async Task Workspace_SetDefaultOrDelete_LeavesOnlyFormat() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = CreateInWorkspace(new() {
      [_workspaceConfigPath] = new("format = 4\nrestart = \"on-failure\"\n"),
    });

    // Act
    await service.SetAsync(Scope.Workspace, "restart", "never", TestContext.Current.CancellationToken);
    string afterSet = fs.File.ReadAllText(_workspaceConfigPath);
    await service.SetAsync(Scope.Workspace, "restart", "on-failure", TestContext.Current.CancellationToken);
    await service.DeleteAsync(Scope.Workspace, "restart", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("format = 4\n", afterSet);
    Assert.Equal("format = 4\n", fs.File.ReadAllText(_workspaceConfigPath));
    Assert.Equal("never", await service.GetAsync(Scope.Workspace, "restart", TestContext.Current.CancellationToken));
  }

  [Theory]
  [InlineData("")]
  [InlineData("always")]
  [InlineData("Never")]
  public async Task Workspace_SetInvalidRestart_FailsAndChangesNothing(string value) {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = CreateInWorkspace([]);

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => service.SetAsync(Scope.Workspace, "restart", value, TestContext.Current.CancellationToken));
    Assert.Contains("on-failure", ex.Message);
    Assert.False(fs.Directory.Exists(Path.Join(_workspace, ".lip")));
  }

  /// Each scope has its own keys: a key of the other scope is not one.
  [Fact]
  public async Task KeyOfTheOtherScope_FailsNamingTheScope() {
    // Arrange
    (MockFileSystem fs, _, ConfigStore service) = CreateInWorkspace([]);

    // Act & Assert
    LipException toWorkspace = await Assert.ThrowsAsync<LipException>(
        () => service.SetAsync(Scope.Workspace, "github_proxy", "https://proxy.com", TestContext.Current.CancellationToken));
    LipException toUser =
        await Assert.ThrowsAsync<LipException>(() => service.GetAsync(Scope.User, "restart", TestContext.Current.CancellationToken));
    Assert.Contains("user configuration scope", toWorkspace.Message);
    Assert.Contains("workspace configuration scope", toUser.Message);
    Assert.False(fs.Directory.Exists(Path.Join(_workspace, ".lip")));
    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  [Theory]
  [InlineData("restart = \"on-failure\"\n")]
  [InlineData("format = 4\nrestart = \"always\"\n")]
  [InlineData("format = 4\nrestart = 1\n")]
  public async Task Workspace_InvalidFile_PrintsErrorAndRestartIsNever(string toml) {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = CreateInWorkspace(new() {
      [_workspaceConfigPath] = new(toml),
    });

    // Act
    string? result = await service.GetAsync(
        Scope.Workspace, "restart", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("never", result);
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task Workspace_UnknownKey_IsIgnored() {
    // Arrange
    (_, Mock<IUserInteraction> ui, ConfigStore service) = CreateInWorkspace(new() {
      [_workspaceConfigPath] = new("format = 4\nfoo = [1]\nrestart = \"on-failure\"\n"),
    });

    // Act & Assert
    Assert.Equal("on-failure", await service.GetAsync(Scope.Workspace, "restart", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintError(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task Get_InvalidGithubProxyOfLiprc_WarnsWithoutItAndHasNoValue() {
    (_, Mock<IUserInteraction> ui, ConfigStore service) = Create(new() {
      [GetLiprcPath()] = new("""{ "github_proxy": "proxy.example/secret" }"""),
    });

    Assert.Null(await service.GetAsync(
        Scope.User, "github_proxy", TestContext.Current.CancellationToken));
    ui.Verify(u => u.PrintWarning(It.Is<string>(
        m => m.Contains("github_proxy") && !m.Contains("secret"))), Times.Once);
  }

  [Fact]
  public async Task Cancelled_FailsAndChangesNothing() {
    (MockFileSystem fs, _, ConfigStore service) = Create([]);
    CancellationToken cancelled = new(canceled: true);

    foreach (Func<Task> use in (Func<Task>[])[
        () => service.GetAsync(Scope.User, "language", cancelled),
        () => service.ListAsync(Scope.User, cancelled),
        () => service.SetAsync(Scope.User, "language", "en", cancelled),
        () => service.DeleteAsync(Scope.User, "language", cancelled),
    ]) {
      LipException ex = await Assert.ThrowsAsync<LipException>(use);
      Assert.Equal(ErrorCodes.PkgTaskCancelled, ex.Code);
    }

    Assert.False(fs.File.Exists(GetConfigPath()));
  }

  [Theory]
  [InlineData(null, "(not configured)")]
  [InlineData("", "(empty: GitHub is reached directly)")]
  [InlineData("https://user:token@p.example/secret?k=v", "https://p.example/...")]
  [InlineData("nonsense", "(a value that is not an absolute URL)")]
  public void DescribeProxy_ShowsOnlySchemeAndHost(string? value, string expected) {
    Assert.Equal(expected, ConfigStore.DescribeProxy(value));
  }

  // What the SDK follows of the configuration (protocol/config.toml.5.scd, github_proxy and run_hooks).
  [Theory]
  [InlineData("", "", false)]
  [InlineData("github_proxy = \"https://proxy.com\"\n", "https://proxy.com", false)]
  [InlineData("github_proxy = \"\"\nrun_hooks = false\n", "", true)]
  [InlineData("run_hooks = true\n", "", false)]
  public async Task ConfiguredHost_FollowsTheUserConfiguration(
      string toml, string githubProxy, bool ignoreScripts) {
    LipWorkspace client = ClientOf(new MockFileSystem(new Dictionary<string, MockFileData> {
      [GetConfigPath()] = new("format = 4\n" + toml),
    }, _workspace));

    LipHost host = await client.ConfiguredHostAsync(TestContext.Current.CancellationToken);

    Assert.Equal(new HostConfig(githubProxy, ignoreScripts), host.Config);
  }

  [Fact]
  public async Task ConfiguredHost_FollowsAChangeOfTheConfiguration() {
    LipWorkspace client = ClientOf(new MockFileSystem(new Dictionary<string, MockFileData>(), _workspace));
    Assert.Equal(new HostConfig(), (await client.ConfiguredHostAsync(
        TestContext.Current.CancellationToken)).Config);

    await client.ConfigStore.SetAsync(
        Scope.User, "github_proxy", "https://proxy.com", TestContext.Current.CancellationToken);

    Assert.Equal("https://proxy.com", (await client.ConfiguredHostAsync(
        TestContext.Current.CancellationToken)).Config!.GithubProxy);
  }

  /// The automatic proxy is that of mainland China, when github_proxy is not configured.
  [Theory]
  [InlineData("1", "https://gh-proxy.org/https://github.com")]
  [InlineData("0", null)]
  public void AutomaticGithubProxy_IsThatOfTheRegion(string mainlandChina, string? expected) {
#if !DEBUG
    Assert.Skip("Only debug builds read LIP_TEST_MAINLAND_CHINA.");
#endif
    Invocation invocation = new("", new Dictionary<string, string> {
      ["LIP_TEST_MAINLAND_CHINA"] = mainlandChina,
    }) {
      OpenStandardInput = () => Stream.Null,
      OpenStandardOutput = () => Stream.Null,
      OpenStandardError = () => Stream.Null,
    };

    Assert.Equal(expected, invocation.Environment.AutomaticGithubProxy());
  }

  private static LipWorkspace ClientOf(MockFileSystem fs) =>
      TuiHarness.CreateWorkspace(fs, Mock.Of<IUserInteraction>(), null, _workspace);

  // lip install and the other commands with --dry-run (protocol/lip.1.scd, "Dry run").
  [Fact]
  public async Task DryRunOfACommand_KeepsLiprcJson_WhichTheCommandConverts() {
    Assert.SkipWhen(OperatingSystem.IsWindows(), "The config directory of Windows is that of the user.");
    using LipProcess lip = new();
    string root = Directory.CreateTempSubdirectory("lip-cli-tests-").FullName;
    try {
      string workspace = Directory.CreateDirectory(Path.Join(root, "ws")).FullName;
      string config = Directory.CreateDirectory(Path.Join(root, "config", "lip")).FullName;
      string liprc = Path.Join(config, "liprc.json");
      await File.WriteAllTextAsync(liprc, _liprcJson, TestContext.Current.CancellationToken);
      Dictionary<string, string> environment = new() {
        ["XDG_CONFIG_HOME"] = Path.Join(root, "config"),
      };

      (int exitCode, _, string stderr) =
          await lip.Run(["update", "--dry-run"], workspace, environment: environment);
      Assert.True(exitCode == 0, stderr);
      Assert.Equal([liprc], Directory.GetFiles(config));

      await lip.Run(["update"], workspace, environment: environment);
      Assert.Equal([Path.Join(config, "config.toml")], Directory.GetFiles(config));
    }
    finally {
      Directory.Delete(root, recursive: true);
    }
  }
}
