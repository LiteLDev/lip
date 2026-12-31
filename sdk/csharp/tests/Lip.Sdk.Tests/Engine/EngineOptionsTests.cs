using System.Reflection;
using System.Text.Json;
using Lip.Sdk.Engine;

namespace Lip.Sdk.Tests.Engine;

/// REQ-SDK-002: the constructors and Deconstruct methods of EngineOptions, those without Concurrent
/// included, which hosts compiled against an SDK without it call.
public class EngineOptionsTests {
  private static readonly string[] s_dirs = ["mods"];

  private static readonly Type[] s_earlier =
      [typeof(string), typeof(string), typeof(string), typeof(bool), typeof(IReadOnlyList<string>)];

  [Fact]
  public void Constructors_WithAndWithoutConcurrent() {
    ConstructorInfo? earlier = typeof(EngineOptions).GetConstructor(s_earlier);
    ConstructorInfo? current = typeof(EngineOptions).GetConstructor([.. s_earlier, typeof(bool)]);

    Assert.NotNull(earlier);
    Assert.NotNull(current);
    Assert.Equal(2, typeof(EngineOptions).GetConstructors().Length);
    Assert.Equal(
        ["Side", "Platform", "GithubProxy", "LegacyRoleVariants", "ProtectedDirs"],
        earlier.GetParameters().Select(p => p.Name));
    // An optional parameter would make new EngineOptions("server", "win-x64") ambiguous.
    Assert.DoesNotContain(earlier.GetParameters(), p => p.IsOptional);
    Assert.Equal(
        new EngineOptions("client", "win-x64", "https://proxy.example", true, s_dirs, false),
        earlier.Invoke(["client", "win-x64", "https://proxy.example", true, s_dirs]));
  }

  [Fact]
  public void Deconstruct_WithAndWithoutConcurrent() {
    MethodInfo? earlier = typeof(EngineOptions).GetMethod(
        "Deconstruct", [.. s_earlier.Select(t => t.MakeByRefType())]);
    MethodInfo? current = typeof(EngineOptions).GetMethod(
        "Deconstruct", [.. s_earlier.Append(typeof(bool)).Select(t => t.MakeByRefType())]);

    Assert.NotNull(earlier);
    Assert.NotNull(current);
    Assert.Equal(typeof(void), earlier.ReturnType);
    Assert.All(earlier.GetParameters(), p => Assert.True(p.IsOut));
    object?[] values = new object?[5];
    earlier.Invoke(
        new EngineOptions("client", "win-x64", "https://proxy.example", true, s_dirs, true), values);
    Assert.Equal(["client", "win-x64", "https://proxy.example", true, s_dirs], values);
  }

  [Fact]
  public void SourceCalls_ChooseTheOverloadOfTheirArguments() {
    EngineOptions two = new("server", "win-x64");
    EngineOptions named = new("server", "win-x64", ProtectedDirs: s_dirs);
    EngineOptions five = new("client", "win-x64", "https://proxy.example", true, s_dirs);
    EngineOptions six = new("client", "win-x64", "https://proxy.example", true, s_dirs, true);

    Assert.Equal(new EngineOptions("server", "win-x64", null, false, null, false), two);
    Assert.Equal(s_dirs, named.ProtectedDirs);
    Assert.False(five.Concurrent);
    Assert.True(six.Concurrent);
    Assert.Equal(six with { Concurrent = false }, five);

    var (side, platform, proxy, variants, dirs) = five;
    Assert.Equal(("client", "win-x64", "https://proxy.example", true), (side, platform, proxy, variants));
    Assert.Same(s_dirs, dirs);
    var (side6, platform6, proxy6, variants6, dirs6, concurrent) = six;
    Assert.Equal((side, platform, proxy, variants), (side6, platform6, proxy6, variants6));
    Assert.Same(s_dirs, dirs6);
    Assert.True(concurrent);
  }

  [Fact]
  public void Json_ReadsAndWritesEveryMember() {
    // System.Text.Json refuses a type with several public constructors unless one is marked.
    EngineOptions options = new("client", "win-x64", "https://proxy.example", true, null, true);

    Assert.Equal(options, JsonSerializer.Deserialize<EngineOptions>(JsonSerializer.Serialize(options)));
    Assert.Equal(
        new EngineOptions("server", "win-x64"),
        JsonSerializer.Deserialize<EngineOptions>("""{ "Side": "server", "Platform": "win-x64" }"""));
  }
}
