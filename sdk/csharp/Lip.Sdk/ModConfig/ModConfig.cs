using System.Globalization;
using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flurl.Http;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Services;

namespace Lip.Sdk.ModConfig;

/// Operations of the module modconfig (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd,
/// "Configuration", "Schemas").
public static class ModConfig {
  /// Lists the configuration files of modDirectory as '/'-separated relative paths.
  public static IReadOnlyList<string> Files(string modDirectory) {
    ArgumentNullException.ThrowIfNull(modDirectory);
    return ModConfigs.Files(SdkTestHooks.FileSystemForPath(modDirectory), modDirectory);
  }

  /// Reads a mod configuration file and loads its schema.
  public static async Task<ReadResult> ReadAsync(
      SchemaSource source,
      string file,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(source);
    ArgumentNullException.ThrowIfNull(file);
    try {
      ModConfigService service = CreateService(source);
      ModConfigReadResult read = await service.ReadAsync(file, cancellationToken);
      return new ReadResult(
          read.Format,
          NodeFromJson(read.Value),
          read.SchemaRef,
          read.SchemaError,
          read.Schema is null ? null : ReportFromInternal(read.Report)) {
        InternalRead = read,
      };
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading mod config was cancelled.", ex);
    }
    catch (ModConfigException ex) {
      throw new LipException(ex.Code, ex.Message, ex);
    }
  }

  /// Validates a change to a mod configuration file from before to after at JSON Pointer
  /// location.
  public static async Task<CheckResult> CheckAsync(
      SchemaSource source,
      string file,
      Node before,
      Node after,
      string location,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(source);
    ArgumentNullException.ThrowIfNull(file);
    ArgumentNullException.ThrowIfNull(before);
    ArgumentNullException.ThrowIfNull(after);
    ArgumentNullException.ThrowIfNull(location);
    try {
      ModConfigService service = CreateService(source);
      ModConfigReadResult read = await service.ReadAsync(file, cancellationToken);
      JsonNode? beforeJson = JsonFromNode(before);
      JsonNode? afterJson = JsonFromNode(after);
      if (beforeJson is null || afterJson is null) {
        return new CheckResult(
            read.Format == "toml" ? "TOML has no null." : "Root cannot be null.",
            read.Schema is null ? null : ReportFromInternal(read.Report));
      }

      ModConfigCheckResult check = ModConfigService.Check(read, beforeJson, afterJson, location);
      return new CheckResult(
          check.Reason,
          read.Schema is null ? null : ReportFromInternal(check.Report));
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Checking mod config was cancelled.", ex);
    }
    catch (ModConfigException ex) {
      throw new LipException(ex.Code, ex.Message, ex);
    }
  }

  /// Saves value to file atomically, preserving TOML comments where unchanged.
  public static async Task SaveAsync(
      SchemaSource source,
      string file,
      Node value,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(source);
    ArgumentNullException.ThrowIfNull(file);
    ArgumentNullException.ThrowIfNull(value);
    try {
      ModConfigService service = CreateService(source);
      JsonNode? json = JsonFromNode(value);
      if (json is null) {
        throw new LipException(ErrorCodes.ModConfigValue, "Configuration root cannot be null.");
      }

      await service.SaveAsync(file, json, cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Saving mod config was cancelled.", ex);
    }
    catch (ModConfigException ex) {
      throw new LipException(ex.Code, ex.Message, ex);
    }
  }

  /// Creates a ConfigEditor for interactive edits on a previously read configuration file.
  public static ConfigEditor Edit(SchemaSource source, string file, ReadResult read) {
    ArgumentNullException.ThrowIfNull(source);
    ArgumentNullException.ThrowIfNull(file);
    ArgumentNullException.ThrowIfNull(read);
    ModConfigService service = CreateService(source);
    ModConfigReadResult internalRead = read.InternalRead ?? new ModConfigReadResult(
        read.Format,
        JsonFromNode(read.Value) ?? new JsonObject(),
        read.SchemaRef,
        read.SchemaRef is not null && read.Value.Type == "object" && read.Value.Keys.Contains("$schema"),
        read.SchemaError,
        ConfigReport.Empty);
    return new ConfigEditor(new InternalConfigEditor(service, file, internalRead), read.Report);
  }

  private static ModConfigService CreateService(SchemaSource source) {
    IFileSystem fs = SdkTestHooks.FileSystemFor(source.Host.Environment);
    CacheService cache = new(fs, new SilentUserInteraction(), source.Host.Environment.CacheDir);
    return new ModConfigService(
        fs,
        source.ModDirectory,
        (url, token) => HostEnvironment.Request(url, source.Host.Environment)
            .WithTimeout(TimeSpan.FromSeconds(15))
            .GetBytesAsync(cancellationToken: token),
        cache);
  }

  internal static Node NodeFromJson(JsonNode? node) {
    if (node is null) {
      return new Node("null", "", false, [], []);
    }

    switch (node) {
      case JsonObject obj: {
          List<string> keys = [];
          List<Node> children = [];
          foreach ((string k, JsonNode? v) in obj) {
            keys.Add(k);
            children.Add(NodeFromJson(v));
          }

          return new Node("object", "", false, keys, children);
        }
      case JsonArray arr:
        return new Node("array", "", false, [], [.. arr.Select(NodeFromJson)]);
      case JsonValue val:
        return val.GetValueKind() switch {
          JsonValueKind.String => new Node("string", val.GetValue<string>(), false, [], []),
          JsonValueKind.Number => new Node("number", val.ToJsonString(), false, [], []),
          JsonValueKind.True => new Node("boolean", "true", true, [], []),
          JsonValueKind.False => new Node("boolean", "false", false, [], []),
          _ => new Node("null", "", false, [], []),
        };
      default:
        return new Node("null", "", false, [], []);
    }
  }

  internal static JsonNode? JsonFromNode(Node node) {
    switch (node.Type) {
      case "object": {
          JsonObject obj = [];
          int count = Math.Min(node.Keys.Count, node.Children.Count);
          for (int i = 0; i < count; i++) {
            obj[node.Keys[i]] = JsonFromNode(node.Children[i]);
          }

          return obj;
        }
      case "array": {
          JsonArray arr = [];
          foreach (Node child in node.Children) {
            arr.Add(JsonFromNode(child));
          }

          return arr;
        }
      case "string":
        return JsonValue.Create(node.Text);
      case "number": {
          try {
            JsonNode? parsed = JsonNode.Parse(node.Text);
            if (parsed is JsonValue v && v.GetValueKind() == JsonValueKind.Number) {
              return v;
            }
          }
          catch (JsonException) {
          }

          throw new LipException(
              ErrorCodes.ModConfigValue, $"'{node.Text}' is not a valid JSON number.");
        }
      case "boolean":
        return JsonValue.Create(node.Bool);
      case "null":
        return null;
      default:
        throw new LipException(
            ErrorCodes.ModConfigValue, $"Unknown configuration node type '{node.Type}'.");
    }
  }

  internal static Report ReportFromInternal(ConfigReport report) {
    Dictionary<string, IReadOnlyList<Issue>> errors = new(StringComparer.Ordinal);
    foreach ((string loc, IReadOnlyList<ConfigIssue> issues) in report.Errors) {
      errors[loc] = [.. issues.Select(i => new Issue(i.Key, i.Message))];
    }

    return new Report(report.Titles, report.Descriptions, errors);
  }

  internal static List<string> ParsePointer(string location) {
    if (string.IsNullOrEmpty(location)) {
      return [];
    }

    if (!location.StartsWith('/')) {
      throw new LipException(
          ErrorCodes.ModConfigValue, $"'{location}' is not a valid JSON Pointer.");
    }

    return [
      .. location[1..].Split('/').Select(s =>
          s.Replace("~1", "/", StringComparison.Ordinal)
              .Replace("~0", "~", StringComparison.Ordinal)),
    ];
  }
}

/// Mod directory and host interfaces used to load and cache configuration schemas.
public sealed record SchemaSource(string ModDirectory, HostServices Host);

/// An order-preserving JSON/TOML value tree node: Type is "object", "array", "string", "number",
/// "boolean" or "null".
public sealed record Node(
    string Type,
    string Text,
    bool Bool,
    IReadOnlyList<string> Keys,
    IReadOnlyList<Node> Children);

/// Result of ModConfig.ReadAsync: Format is "json" or "toml".
public sealed record ReadResult(
    string Format,
    Node Value,
    string? SchemaRef,
    string? SchemaError,
    Report? Report) {
  internal ModConfigReadResult? InternalRead { get; init; }
}

/// Result of ModConfig.CheckAsync: Reason is null when the change is accepted.
public sealed record CheckResult(string? Reason, Report? Report);

/// Schema evaluation report keyed by JSON Pointer.
public sealed record Report(
    IReadOnlyDictionary<string, string> Titles,
    IReadOnlyDictionary<string, string> Descriptions,
    IReadOnlyDictionary<string, IReadOnlyList<Issue>> Errors);

/// One schema validation issue at a location.
public sealed record Issue(string Key, string Message);

/// Interactive editor over a mod configuration value (prot/lip-sdk.3.scd, "modconfig"). Invalid
/// edits throw LipException (ERR_MODCFG_VALUE).
public sealed class ConfigEditor {
  private readonly InternalConfigEditor _inner;
  private Report? _report;

  internal ConfigEditor(InternalConfigEditor inner, Report? initialReport) {
    _inner = inner;
    _report = initialReport;
  }

  public Node Value => ModConfig.NodeFromJson(_inner.Root);

  public Report? Report => _report;

  public void Set(string location, Node value) {
    ArgumentNullException.ThrowIfNull(location);
    ArgumentNullException.ThrowIfNull(value);
    List<string> path = ModConfig.ParsePointer(location);
    JsonNode? json = ModConfig.JsonFromNode(value);
    Apply(_inner.Set(path, json));
  }

  public void AddMember(string location, string key) {
    ArgumentNullException.ThrowIfNull(location);
    ArgumentNullException.ThrowIfNull(key);
    List<string> path = ModConfig.ParsePointer(location);
    Apply(_inner.AddMember(path, key, JsonValue.Create("")));
  }

  public void AddElement(string location) {
    ArgumentNullException.ThrowIfNull(location);
    List<string> path = ModConfig.ParsePointer(location);
    Apply(_inner.AddElement(path, JsonValue.Create("")));
  }

  public void Remove(string location) {
    ArgumentNullException.ThrowIfNull(location);
    List<string> path = ModConfig.ParsePointer(location);
    Apply(_inner.Remove(path));
  }

  public bool IsReadOnly(string location) {
    ArgumentNullException.ThrowIfNull(location);
    List<string> path = ModConfig.ParsePointer(location);
    return _inner.IsReadOnly(path);
  }

  private void Apply(ConfigEditOutcome outcome) {
    if (outcome.Taken) {
      if (_report is not null) {
        _report = ModConfig.ReportFromInternal(_inner.Report);
      }

      return;
    }

    string message = outcome.Problem switch {
      ConfigEditProblem.ReadOnly => "This value is read-only.",
      ConfigEditProblem.TomlNull => "TOML does not support null values.",
      ConfigEditProblem.Exists => $"A member named '{outcome.Name}' already exists.",
      ConfigEditProblem.EmptyName => "Member name must not be empty.",
      ConfigEditProblem.Schema => outcome.Reason ?? "Value rejected by schema.",
      _ => "The edit could not be applied at the specified location.",
    };
    throw new LipException(ErrorCodes.ModConfigValue, message);
  }
}
