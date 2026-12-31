using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Lip.Sdk.Tests;

// REQ-SDK-002
/// Audits the exported public API surface of Lip.Sdk against the normative stub files in
/// protocol/sdk/csharp/*.cs (AGENTS.md; protocol/lip-protocol.7.scd; protocol/lip-sdk.3.scd): zero undeclared
/// public types, namespaces, or members, and every declared public type and member present.
public sealed partial class PublicApiAuditTests {
  private static string ProtCSharpDir {
    get {
      DirectoryInfo? dir = new(AppContext.BaseDirectory);
      while (dir is not null) {
        string candidate = Path.Join(dir.FullName, "protocol", "sdk", "csharp");
        if (Directory.Exists(candidate)) {
          return candidate;
        }

        dir = dir.Parent;
      }

      throw new DirectoryNotFoundException("Could not locate protocol/sdk/csharp from test directory.");
    }
  }

  private static readonly string[] s_expectedNamespaces = [
    "Lip.Sdk",
    "Lip.Sdk.Config",
    "Lip.Sdk.Engine",
    "Lip.Sdk.Host",
    "Lip.Sdk.Ids",
    "Lip.Sdk.PackageFile",
    "Lip.Sdk.Sources",
    "Lip.Sdk.Versions",
  ];

  [Fact]
  public void ExportedNamespaces_AreExactlyThe8NormativeNamespaces() {
    string[] actual = [
      .. typeof(LipException).Assembly.GetExportedTypes()
          .Select(t => t.Namespace ?? "")
          .Distinct(StringComparer.Ordinal)
          .Order(StringComparer.Ordinal),
    ];

    // REQ-SDK-002
    Assert.Equal(s_expectedNamespaces, actual);
  }

  [Fact]
  public void ExportedTypes_MatchProtStubsExactly() {
    Dictionary<string, HashSet<string>> expected = ParseProtTypeMembers();
    Type[] exported = typeof(LipException).Assembly.GetExportedTypes();

    HashSet<string> actualTypeNames = new(
        exported.Select(t => t.FullName!), StringComparer.Ordinal);
    HashSet<string> expectedTypeNames = new(expected.Keys, StringComparer.Ordinal);

    string[] extraTypes = [.. actualTypeNames.Except(expectedTypeNames).Order(StringComparer.Ordinal)];
    string[] missingTypes = [.. expectedTypeNames.Except(actualTypeNames).Order(StringComparer.Ordinal)];

    // REQ-SDK-002: compare the exported types and the declarations in both directions.
    Assert.True(
        extraTypes.Length == 0 && missingTypes.Length == 0,
        $"Public type mismatch against protocol/sdk/csharp/*.cs.\n"
        + $"Extra public types: [{string.Join(", ", extraTypes)}]\n"
        + $"Missing public types: [{string.Join(", ", missingTypes)}]");
  }

  [Fact]
  public void ExportedMembers_MatchProtStubsExactly() {
    Dictionary<string, HashSet<string>> expected = ParseProtTypeMembers();
    List<string> mismatches = [];

    foreach (Type type in typeof(LipException).Assembly.GetExportedTypes()
        .OrderBy(t => t.FullName, StringComparer.Ordinal)) {
      if (!expected.TryGetValue(type.FullName!, out HashSet<string>? expectedMembers)) {
        continue;
      }

      HashSet<string> actualMembers = CollectActualPublicMembers(type);
      string[] extra = [.. actualMembers.Except(expectedMembers).Order(StringComparer.Ordinal)];
      string[] missing = [.. expectedMembers.Except(actualMembers).Order(StringComparer.Ordinal)];
      if (extra.Length > 0 || missing.Length > 0) {
        mismatches.Add(
            $"{type.FullName}: extra=[{string.Join(", ", extra)}] missing=[{string.Join(", ", missing)}]");
      }
    }

    // REQ-SDK-002: check for both missing and undeclared public members.
    Assert.True(
        mismatches.Count == 0,
        "Public member mismatch against protocol/sdk/csharp/*.cs:\n"
        + string.Join("\n", mismatches));
  }

  private static HashSet<string> CollectActualPublicMembers(Type type) {
    HashSet<string> members = new(StringComparer.Ordinal);
    if (type.IsEnum) {
      foreach (string name in Enum.GetNames(type)) {
        members.Add($"enum:{name}");
      }

      return members;
    }

    const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance
        | BindingFlags.Static | BindingFlags.DeclaredOnly;

    foreach (ConstructorInfo ctor in type.GetConstructors(flags)) {
      // Skip compiler-generated record copy constructors (protected, already excluded by Public).
      members.Add($"ctor:{ctor.GetParameters().Length}");
    }

    foreach (FieldInfo field in type.GetFields(flags)) {
      if (!field.IsSpecialName) {
        members.Add($"field:{field.Name}");
      }
    }

    foreach (PropertyInfo prop in type.GetProperties(flags)) {
      if (prop.Name == "EqualityContract") {
        continue;
      }

      members.Add($"prop:{prop.Name}");
    }

    bool isRecord = type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null;
    foreach (MethodInfo method in type.GetMethods(flags)) {
      if (method.IsSpecialName) {
        continue;
      }

      if (isRecord && method.Name is "Equals" or "GetHashCode" or "ToString"
          or "<Clone>$") {
        continue;
      }

      // The Deconstruct of the primary constructor of a record; any other one is declared.
      if (isRecord && method.Name == "Deconstruct"
          && method.IsDefined(typeof(CompilerGeneratedAttribute))) {
        continue;
      }

      members.Add($"method:{method.Name}/{method.GetParameters().Length}");
    }

    return members;
  }

  private static Dictionary<string, HashSet<string>> ParseProtTypeMembers() {
    Dictionary<string, HashSet<string>> result = new(StringComparer.Ordinal);
    string[] files = Directory.GetFiles(ProtCSharpDir, "*.cs");
    Assert.Equal(8, files.Length);

    foreach (string file in files) {
      string raw = File.ReadAllText(file);
      // Strip single-line comments.
      string text = CommentRegex().Replace(raw, "");
      Match nsMatch = NamespaceRegex().Match(text);
      Assert.True(nsMatch.Success, $"Missing namespace in {file}");
      string ns = nsMatch.Groups[1].Value;

      foreach (Match m in TypeDeclRegex().Matches(text)) {
        string kind = m.Groups["kind"].Value;
        string name = m.Groups["name"].Value;
        string fullName = $"{ns}.{name}";
        HashSet<string> members = new(StringComparer.Ordinal);
        result[fullName] = members;

        string primaryParams = m.Groups["params"].Value;
        string terminator = m.Groups["term"].Value;

        if (kind == "record" && primaryParams.Length > 0) {
          List<string> paramNames = ParseParamNames(primaryParams);
          members.Add($"ctor:{paramNames.Count}");
          foreach (string p in paramNames) {
            members.Add($"prop:{p}");
          }
        } else if (kind == "class" && primaryParams.Length > 0) {
          members.Add($"ctor:{CountParams(primaryParams)}");
        }

        if (terminator == "{") {
          int bodyStart = m.Index + m.Length;
          string body = ExtractBraceBody(text, bodyStart);
          if (kind == "enum") {
            foreach (string entry in body.Split(',', StringSplitOptions.RemoveEmptyEntries)) {
              string trimmed = entry.Trim();
              if (trimmed.Length > 0) {
                members.Add($"enum:{trimmed}");
              }
            }
          } else {
            ParseClassOrInterfaceBody(kind, name, body, members);
          }
        }
      }
    }

    return result;
  }

  private static void ParseClassOrInterfaceBody(
      string kind, string typeName, string body, HashSet<string> members) {
    bool isInterface = kind == "interface";
    bool isStaticClass = kind == "static class";
    bool hasAnyCtor = members.Any(m => m.StartsWith("ctor:", StringComparison.Ordinal))
        || InternalCtorRegex().IsMatch(body);

    foreach (Match m in ConstFieldRegex().Matches(body)) {
      members.Add($"field:{m.Groups["name"].Value}");
    }

    foreach (Match m in PropertyRegex().Matches(body)) {
      if (isInterface || m.Groups["pub"].Success) {
        members.Add($"prop:{m.Groups["name"].Value}");
      }
    }

    foreach (Match m in PublicCtorRegex().Matches(body)) {
      if (m.Groups["name"].Value == typeName) {
        hasAnyCtor = true;
        members.Add($"ctor:{CountParams(m.Groups["params"].Value)}");
      }
    }

    foreach (Match m in MethodRegex().Matches(body)) {
      string mName = m.Groups["name"].Value;
      if (mName == typeName) {
        continue;
      }

      if (isInterface || m.Groups["pub"].Success) {
        members.Add($"method:{mName}/{CountParams(m.Groups["params"].Value)}");
      }
    }

    // Classes with neither public nor internal constructors get a default public 0-arg constructor.
    if (kind == "class" && !isStaticClass && !hasAnyCtor) {
      members.Add("ctor:0");
    }
  }

  private static string ExtractBraceBody(string text, int startAfterOpenBrace) {
    int depth = 1;
    int i = startAfterOpenBrace;
    while (i < text.Length && depth > 0) {
      if (text[i] == '{') {
        depth++;
      } else if (text[i] == '}') {
        depth--;
      }

      i++;
    }

    return text[startAfterOpenBrace..(i - 1)];
  }

  private static List<string> ParseParamNames(string paramList) {
    List<string> names = [];
    foreach (string part in SplitTopLevel(paramList)) {
      string trimmed = part.Trim();
      if (trimmed.Length == 0) {
        continue;
      }

      int eq = trimmed.IndexOf('=');
      if (eq >= 0) {
        trimmed = trimmed[..eq].Trim();
      }

      string[] tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
      if (tokens.Length >= 2) {
        names.Add(tokens[^1]);
      }
    }

    return names;
  }

  private static int CountParams(string paramList) =>
      SplitTopLevel(paramList).Count(p => p.Trim().Length > 0);

  private static List<string> SplitTopLevel(string input) {
    List<string> parts = [];
    int angle = 0;
    int paren = 0;
    int start = 0;
    for (int i = 0; i < input.Length; i++) {
      switch (input[i]) {
        case '<': angle++; break;
        case '>': angle--; break;
        case '(': paren++; break;
        case ')': paren--; break;
        case ',' when angle == 0 && paren == 0:
          parts.Add(input[start..i]);
          start = i + 1;
          break;
      }
    }

    if (start < input.Length) {
      parts.Add(input[start..]);
    }

    return parts;
  }

  [GeneratedRegex(@"//[^\r\n]*")]
  private static partial Regex CommentRegex();

  [GeneratedRegex(@"namespace\s+([A-Za-z0-9_.]+)\s*;")]
  private static partial Regex NamespaceRegex();

  [GeneratedRegex(
      @"public\s+(?:sealed\s+)?(?<kind>static\s+class|class|record|interface|enum)\s+(?<name>[A-Za-z0-9_]+)(?:\s*\((?<params>[^)]*)\))?[^{;]*(?<term>[{;])",
      RegexOptions.Singleline)]
  private static partial Regex TypeDeclRegex();

  [GeneratedRegex(@"internal\s+[A-Za-z0-9_]+\s*\(")]
  private static partial Regex InternalCtorRegex();

  [GeneratedRegex(@"public\s+const\s+[A-Za-z0-9_<>?.,\s]+\s+(?<name>[A-Za-z0-9_]+)\s*=")]
  private static partial Regex ConstFieldRegex();

  [GeneratedRegex(@"(?<pub>public\s+)?(?:static\s+)?[A-Za-z0-9_<>?.,]+\s+(?<name>[A-Za-z0-9_]+)\s*\{\s*get;")]
  private static partial Regex PropertyRegex();

  [GeneratedRegex(@"public\s+(?<name>[A-Za-z0-9_]+)\s*\((?<params>[^)]*)\)\s*(?::\s*this\([^)]*\)\s*)?=>", RegexOptions.Singleline)]
  private static partial Regex PublicCtorRegex();

  [GeneratedRegex(
      @"(?:(?<pub>public)\s+)?(?:static\s+)?[A-Za-z0-9_.]+(?:<[A-Za-z0-9_<>?.,\[\] ]+>)?(?:\[\])?\??\s+(?<name>[A-Za-z0-9_]+)\s*\((?<params>[^)]*)\)\s*(?:=>|;)",
      RegexOptions.Singleline)]
  private static partial Regex MethodRegex();
}
