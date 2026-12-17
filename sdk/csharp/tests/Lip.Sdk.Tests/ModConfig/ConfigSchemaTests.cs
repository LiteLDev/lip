using System.IO.Abstractions.TestingHelpers;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.ModConfig;
using Lip.Sdk.Services;
using Moq;

namespace Lip.Sdk.Tests.ModConfig;

/// The schemas of the configuration files of mods (prot/lip-tui.1.scd, "Schemas").
public class ConfigSchemaTests {
  private static readonly string _root = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";

  private const string Schema = """
      {
        "$schema": "http://json-schema.org/draft-07/schema#",
        "type": "object",
        "properties": {
          "max": { "title": "Maximum", "description": "How many.", "type": "integer", "maximum": 10 },
          "name": { "$ref": "names.schema.json" },
          "tags": { "type": "array", "maxItems": 2 }
        }
      }
      """;

  private const string Names = """{ "description": "A name.", "type": "string", "minLength": 1 }""";

  private static string P(params string[] segments) => Path.Join([_root, .. segments]);

  private static MockFileSystem Files(params (string Path, string Text)[] files) {
    MockFileSystem fs = new(new Dictionary<string, MockFileData>(), _root);
    foreach ((string path, string text) in files) {
      fs.AddFile(path, new MockFileData(text));
    }

    return fs;
  }

  private static Task<ConfigSchema?> Load(
      MockFileSystem fs, string file, string text,
      Func<string, CancellationToken, Task<byte[]>>? get = null) {
    JsonNode value = file.EndsWith(".toml", StringComparison.Ordinal)
        ? TomlConfigFile.Parse(text).Value
        : JsonConfigFile.Parse(text);
    return ConfigSchema.Load(
        fs, file, P("mods", "M"), text, value,
        get ?? ((url, _) => throw new HttpRequestException($"offline: {url}")),
        new CacheService(fs, new Mock<IUserInteraction>().Object));
  }

  [Theory]
  [InlineData("config.json", """{ "$schema": "a.schema.json", "x": 1 }""", "a.schema.json", true)]
  [InlineData("config.toml", "# c\n#:schema  b.schema.json \n\nx = 1\n", "b.schema.json", false)]
  [InlineData("config.toml", "\"$schema\" = \"c.schema.json\"\n", "c.schema.json", true)]
  [InlineData("config.toml", "x = 1\n#:schema late.json\n", null, false)]
  [InlineData("config.json", """{ "$schema": 1 }""", null, false)]
  public void WrittenReference_IsTheMemberOrTheDirective(
      string name, string text, string? expected, bool member) {
    JsonNode value = name.EndsWith(".toml", StringComparison.Ordinal)
        ? TomlConfigFile.Parse(text).Value
        : JsonConfigFile.Parse(text);
    Assert.Equal(expected, ConfigSchema.WrittenReference(name, text, value, out bool fromMember));
    Assert.Equal(member, fromMember);
  }

  [Fact]
  public async Task TheSchemaNextToTheFile_IsUsedWithoutAReference() {
    MockFileSystem fs = Files(
        (P("mods", "M", "config", "config.schema.json"), Schema),
        (P("mods", "M", "config", "names.schema.json"), Names));

    ConfigSchema schema = (await Load(
        fs, P("mods", "M", "config", "config.toml"), "max = 3\nname = \"\"\n"))!;
    Assert.Equal("config.schema.json", schema.Reference);

    ConfigReport report = schema.Evaluate(JsonNode.Parse("""{ "max": 30, "name": "" }""")!);
    Assert.Equal("Maximum", report.Title("/max"));
    Assert.Equal("How many.", report.Description("/max"));
    Assert.Equal("A name.", report.Description("/name"));
    Assert.True(report.HasErrorAtOrBelow("/max"));
    Assert.True(report.HasErrorAtOrBelow(""));
    Assert.False(report.HasErrorAtOrBelow("/tags"));
  }

  [Fact]
  public async Task WithoutASchema_LoadGivesNull() {
    Assert.Null(await Load(Files(), P("mods", "M", "config.json"), "{}"));
  }

  [Fact]
  public async Task NewErrorAtOrBelow_IsOnlyAnErrorThatTheChangeBrings() {
    MockFileSystem fs = Files(
        (P("mods", "M", "s.json"), Schema), (P("mods", "M", "names.schema.json"), Names));
    ConfigSchema schema = (await Load(
        fs, P("mods", "M", "config.json"), """{ "$schema": "s.json", "max": 30 }"""))!;

    ConfigReport before = schema.Evaluate(JsonNode.Parse("""{ "max": 30, "tags": [1] }""")!);
    // max was already too large: changing it to another value too large is not a new error.
    Assert.Null(schema.Evaluate(JsonNode.Parse("""{ "max": 40, "tags": [1] }""")!)
        .NewErrorAtOrBelow(before, "/max"));
    Assert.NotNull(schema.Evaluate(JsonNode.Parse("""{ "max": 30, "tags": [1, 2, 3] }""")!)
        .NewErrorAtOrBelow(before, "/tags"));
    Assert.Null(schema.Evaluate(JsonNode.Parse("""{ "max": 30, "tags": [1, 2] }""")!)
        .NewErrorAtOrBelow(before, "/tags"));
  }

  [Theory]
  [InlineData("../Other/s.json")]
  [InlineData("http://example.com/s.json")]
  [InlineData("file:///etc/s.json")]
  [InlineData("missing.json")]
  public async Task AReferenceThatCannotBeUsed_Throws(string reference) {
    MockFileSystem fs = Files((P("mods", "Other", "s.json"), Schema));
    await Assert.ThrowsAsync<ConfigSchemaException>(() => Load(
        fs, P("mods", "M", "config.json"), $$"""{ "$schema": "{{reference}}" }"""));
  }

  [Fact]
  public async Task AUrl_IsGotAndCached_AndTheCacheServesItOffline() {
    MockFileSystem fs = Files((P("mods", "M", "names.schema.json"), Names));
    const string Url = "https://example.com/s.json";
    const string Json = """{ "properties": { "a": { "description": "From the web." } } }""";
    List<string> got = [];

    ConfigSchema online = (await Load(
        fs, P("mods", "M", "config.json"), $$"""{ "$schema": "{{Url}}" }""",
        (url, _) => {
          got.Add(url);
          return Task.FromResult(Encoding.UTF8.GetBytes(Json));
        }))!;
    Assert.Equal([Url], got);
    Assert.Equal(
        "From the web.", online.Evaluate(JsonNode.Parse("""{ "a": 1 }""")!).Description("/a"));

    ConfigSchema offline = (await Load(
        fs, P("mods", "M", "config.json"), $$"""{ "$schema": "{{Url}}" }"""))!;
    Assert.Equal(
        "From the web.", offline.Evaluate(JsonNode.Parse("""{ "a": 1 }""")!).Description("/a"));
  }

  [Fact]
  public async Task AUrlThatIsNotCached_Offline_Throws() {
    await Assert.ThrowsAsync<ConfigSchemaException>(() => Load(
        Files(), P("mods", "M", "config.json"), """{ "$schema": "https://example.com/x.json" }"""));
  }

  [Fact]
  public async Task ASchemaThatIsNotJson_Throws() {
    MockFileSystem fs = Files((P("mods", "M", "config.schema.json"), "{ not json"));
    await Assert.ThrowsAsync<ConfigSchemaException>(() => Load(
        fs, P("mods", "M", "config.json"), "{}"));
  }
}
