using System.IO.Abstractions.TestingHelpers;
using System.Text.Json.Nodes;
using Lip.Sdk.ModConfig;
using ConfigEditor = Lip.Sdk.ModConfig.InternalConfigEditor;

namespace Lip.Sdk.Tests.ModConfig;

/// The configuration files of a mod: reading, checking, editing and saving them
/// (prot/lip-tui.1.scd, "Configuration" and "Schemas").
public class ModConfigServiceTests {
  private static readonly string _mod = OperatingSystem.IsWindows() ? @"C:\ws\mods\M" : "/ws/mods/M";

  private const string Schema = """
      { "type": "object",
        "properties": { "max": { "title": "Maximum", "type": "integer", "maximum": 10 } } }
      """;

  private static (MockFileSystem Fs, ModConfigService Service) Mod(
      params (string Rel, string Text)[] files) {
    MockFileSystem fs = new();
    fs.AddDirectory(_mod);
    foreach ((string rel, string text) in files) {
      fs.AddFile(fs.Path.Join(_mod, rel), new MockFileData(text));
    }

    return (fs, new ModConfigService(fs, _mod));
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public void Files_AreTheConfigFilesOfTheModDirectory() {
    (MockFileSystem fs, _) = Mod(
        ("config/b.json", "{}"), ("config/sub/a.toml", ""), ("config/notes.txt", ""),
        ("config.toml", ""), ("other.json", "{}"));

    Assert.Equal(
        ["config.toml", "config/b.json", "config/sub/a.toml"],
        ModConfigService.Files(fs, _mod));
  }

  [Fact]
  public async Task ReadAsync_JsonWithSchema_GivesTheValueAndTheReport() {
    (_, ModConfigService service) = Mod(
        ("config/c.json", """{ "$schema": "../s.schema.json", "max": 11 } // over"""),
        ("s.schema.json", Schema));

    ModConfigReadResult read = await service.ReadAsync("config/c.json", Token);

    Assert.Equal("json", read.Format);
    Assert.Equal("../s.schema.json", read.SchemaRef);
    Assert.True(read.SchemaMember);
    Assert.Null(read.SchemaError);
    Assert.Equal(11, read.Value["max"]!.GetValue<int>());
    Assert.Equal("Maximum", read.Report.Titles["/max"]);
    Assert.True(read.Report.HasErrorAtOrBelow("/max"));
    Assert.Single(read.Report.Errors["/max"]);
  }

  [Fact]
  public async Task ReadAsync_SchemaThatCannotBeUsed_IsReportedNotThrown() {
    (_, ModConfigService service) = Mod(
        ("config.json", """{ "$schema": "https://example.com/s.json" }"""));

    ModConfigReadResult read = await service.ReadAsync("config.json", Token);

    Assert.NotNull(read.SchemaError);
    Assert.Empty(read.Report.Errors);
  }

  [Theory]
  [InlineData("../x.json", ModConfigException.CodePath)]
  [InlineData("config/notes.txt", ModConfigException.CodePath)]
  [InlineData("manifest.json", ModConfigException.CodePath)]
  [InlineData("config/missing.json", ModConfigException.CodeRead)]
  [InlineData("config/bad.json", ModConfigException.CodeParse)]
  public async Task ReadAsync_Failures_HaveTheirCodes(string rel, string code) {
    (_, ModConfigService service) = Mod(("config/bad.json", "{ nope"));

    ModConfigException ex = await Assert.ThrowsAsync<ModConfigException>(
        () => service.ReadAsync(rel, Token));

    Assert.Equal(code, ex.Code);
  }

  [Fact]
  public async Task CheckAsync_NewSchemaErrorOrTomlNull_IsNotTaken() {
    (_, ModConfigService service) = Mod(
        ("config/c.json", """{ "$schema": "../s.schema.json", "max": 1 }"""),
        ("s.schema.json", Schema), ("config/t.toml", "a = 1\n"));
    JsonNode before = JsonNode.Parse("""{ "$schema": "../s.schema.json", "max": 1 }""")!;

    ModConfigCheckResult over = await service.CheckAsync(
        "config/c.json", before, JsonNode.Parse("""{ "$schema": "../s.schema.json", "max": 12 }""")!,
        "/max", Token);
    ModConfigCheckResult fine = await service.CheckAsync(
        "config/c.json", before, JsonNode.Parse("""{ "$schema": "../s.schema.json", "max": 2 }""")!,
        "/max", Token);
    ModConfigCheckResult nulled = await service.CheckAsync(
        "config/t.toml", JsonNode.Parse("""{ "a": 1 }""")!, JsonNode.Parse("""{ "a": null }""")!,
        "/a", Token);

    Assert.NotNull(over.Reason);
    Assert.False(over.Null);
    Assert.Null(fine.Reason);
    Assert.True(nulled.Null);
    Assert.NotNull(nulled.Reason);
  }

  [Fact]
  public async Task SaveAsync_TomlKeepsItsComments_JsonIsWrittenAsJson() {
    (MockFileSystem fs, ModConfigService service) = Mod(
        ("config/t.toml", "# keep\na = 1 # one\nb = 2\n"), ("config/c.json", "{ // c\n\"x\": 1 }"));

    await service.SaveAsync("config/t.toml", JsonNode.Parse("""{ "a": 3, "b": 2 }""")!, Token);
    await service.SaveAsync("config/c.json", JsonNode.Parse("""{ "x": 2 }""")!, Token);
    ModConfigException ex = await Assert.ThrowsAsync<ModConfigException>(() =>
        service.SaveAsync("config/t.toml", JsonNode.Parse("""{ "a": null }""")!, Token));

    Assert.Equal("# keep\na = 3 # one\nb = 2\n", fs.File.ReadAllText(fs.Path.Join(_mod, "config", "t.toml")));
    Assert.Equal("{\n    \"x\": 2\n}\n", fs.File.ReadAllText(fs.Path.Join(_mod, "config", "c.json")).Replace("\r\n", "\n"));
    Assert.Equal(ModConfigException.CodeValue, ex.Code);
    Assert.False(fs.File.Exists(fs.Path.Join(_mod, "config", "t.toml.tmp")));
  }

  [Fact]
  public async Task Editor_EditsAreCheckedThenSaved() {
    (MockFileSystem fs, ModConfigService service) = Mod(
        ("config.json", """{ "$schema": "s.schema.json", "version": 2, "max": 1, "list": [1] }"""),
        ("s.schema.json", Schema));
    ConfigEditor editor = new(service, "config.json", await service.ReadAsync("config.json", Token));

    Assert.True(editor.IsReadOnly(["$schema"]));
    Assert.True(editor.IsReadOnly(["version"]));
    Assert.False(editor.IsReadOnly(["max"]));
    Assert.Equal(ConfigEditProblem.ReadOnly, editor.Set(["version"], 3).Problem);
    ConfigEditOutcome refused = editor.Set(["max"], 99);
    Assert.Equal(ConfigEditProblem.Schema, refused.Problem);
    Assert.NotNull(refused.Reason);
    Assert.False(editor.IsDirty);

    Assert.True(editor.Set(["max"], 5).Taken);
    Assert.True(editor.AddElement(["list"], 2).Taken);
    Assert.True(editor.AddMember([], "new", "x").Taken);
    Assert.Equal(ConfigEditProblem.Exists, editor.AddMember([], "new", "y").Problem);
    Assert.Equal(ConfigEditProblem.EmptyName, editor.AddMember([], "", "y").Problem);
    Assert.True(editor.Remove(["list", "0"]).Taken);
    Assert.Equal(ConfigEditProblem.Failed, editor.Remove(["list", "5"]).Problem);
    Assert.Equal("/a~1b~0c", ConfigEditor.Pointer(["a/b~c"]));
    Assert.Equal(2, editor.Get(["list", "0"])!.GetValue<int>());
    Assert.True(editor.IsDirty);

    await editor.SaveAsync(Token);

    Assert.False(editor.IsDirty);
    JsonNode saved = JsonNode.Parse(fs.File.ReadAllText(fs.Path.Join(_mod, "config.json")))!;
    Assert.Equal(5, saved["max"]!.GetValue<int>());
    Assert.Equal("x", saved["new"]!.GetValue<string>());
    Assert.Equal("[2]", saved["list"]!.ToJsonString());
  }

  [Fact]
  public async Task Editor_TomlHoldsNoNull() {
    (_, ModConfigService service) = Mod(("config.toml", "a = 1\n"));
    ConfigEditor editor = new(service, "config.toml", await service.ReadAsync("config.toml", Token));

    Assert.True(editor.IsToml);
    Assert.Equal(ConfigEditProblem.TomlNull, editor.Set(["a"], null).Problem);
  }
}
