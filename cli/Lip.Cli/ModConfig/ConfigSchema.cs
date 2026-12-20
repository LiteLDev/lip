using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Pointer;
using Json.Schema;
using Lip.Cli.Internal;
using Lip.Sdk;

namespace Lip.Cli.Modules.ModConfig;

/// Thrown when the schema of a configuration file cannot be used: it cannot be got or read, or
/// a reference of it cannot be. The message says why.
internal sealed class ConfigSchemaException(string message, Exception? inner = null)
    : LipException(ErrorCodes.PkgOperationFailed, message, inner);

/// The schema of a configuration file of a mod (protocol/lip-tui.1.scd, "Schemas"): a JSON Schema
/// that the value of the file is validated against, and that gives its values titles and
/// descriptions.
internal sealed class ConfigSchema {
  private static readonly EvaluationOptions _evaluation = new() {
    OutputFormat = OutputFormat.List,
    // The title and the description of a value that is not valid are shown too.
    PreserveDroppedAnnotations = true,
  };

  private static readonly UTF8Encoding _strictUtf8 = new(false, throwOnInvalidBytes: true);

  private readonly JsonSchema _schema;

  private ConfigSchema(JsonSchema schema, string reference) {
    _schema = schema;
    Reference = reference;
  }

  /// The schema reference, as the file writes it or as it is found next to it.
  public string Reference { get; }

  /// The schema reference that the file writes: for a JSON file, the string member $schema of
  /// its object; for a TOML file, the first "#:schema" line of the comments that start it, or
  /// else the string key $schema. Null when it writes none. FromMember says whether it is the
  /// member or key $schema.
  public static string? WrittenReference(
      string fileName, string text, JsonNode value, out bool fromMember) {
    fromMember = false;
    if (fileName.EndsWith(".toml", StringComparison.OrdinalIgnoreCase)
        && Directive(text) is { } directive) {
      return directive;
    }

    if (value is JsonObject root && root["$schema"] is JsonValue member
        && member.GetValueKind() == JsonValueKind.String) {
      fromMember = true;
      return member.GetValue<string>();
    }

    return null;
  }

  /// The rest of the first line that starts with "#:schema" among the comment lines and blank
  /// lines that start a TOML text, without the spaces around it.
  private static string? Directive(string text) {
    foreach (string raw in text.TrimStart('﻿').Split('\n')) {
      string line = raw.TrimEnd('\r').Trim(' ', '\t');
      if (line.Length == 0) {
        continue;
      }

      if (!line.StartsWith('#')) {
        return null;
      }

      if (line.StartsWith("#:schema", StringComparison.Ordinal)) {
        string rest = line["#:schema".Length..];
        if (rest.Length == 0 || rest[0] is ' ' or '\t') {
          return rest.Trim(' ', '\t') is { Length: > 0 } reference ? reference : null;
        }
      }
    }

    return null;
  }

  /// The name of the schema found next to a file that writes no reference: <stem>.schema.json.
  public static string DefaultReference(string fileName) =>
      Path.GetFileNameWithoutExtension(fileName) + ".schema.json";

  /// Loads the schema of a file. file is the absolute path of the file, modDirectory that of
  /// the directory of its mod; get reads the body of an HTTPS URL, and cache keeps it. Null
  /// when the file writes no reference and has no schema next to it. Throws
  /// ConfigSchemaException.
  public static async Task<ConfigSchema?> Load(
      IFileSystem fs,
      string file,
      string modDirectory,
      string text,
      JsonNode value,
      Func<string, CancellationToken, Task<byte[]>> get,
      CliCache? cache,
      CancellationToken cancellationToken = default) {
    string fileName = fs.Path.GetFileName(file);
    string? reference = WrittenReference(fileName, text, value, out _);
    if (reference is null) {
      string candidate = fs.Path.Join(fs.Path.GetDirectoryName(file), DefaultReference(fileName));
      if (!fs.File.Exists(candidate)) {
        return null;
      }

      reference = DefaultReference(fileName);
    }

    Uri fileUri = FileUri(fs, file);
    Uri directory = FileUri(fs, modDirectory.TrimEnd('/', '\\') + fs.Path.DirectorySeparatorChar);
    Resolver resolver = new(fs, directory, get, cache, cancellationToken);
    Uri uri = resolver.Resolve(fileUri, reference);
    return await Task.Run(() => {
      SchemaRegistry registry = new() { Fetch = (u, r) => resolver.Document(u, r) };
      JsonSchema schema = resolver.Document(uri, registry) as JsonSchema
          ?? throw new ConfigSchemaException($"{reference} is not a JSON Schema.");
      return new ConfigSchema(schema, reference);
    }, cancellationToken);
  }

  /// Validates a value: the titles, the descriptions and the errors at each location.
  public ConfigReport Evaluate(JsonNode value) {
    using JsonDocument document = JsonDocument.Parse(value.ToJsonString());
    EvaluationResults results = _schema.Evaluate(document.RootElement, _evaluation);
    return new ConfigReport(results);
  }

  private static Uri FileUri(IFileSystem fs, string path) {
    string full = fs.Path.GetFullPath(path).Replace('\\', '/');
    return new Uri("file://" + (full.StartsWith('/') ? "" : "/") + full);
  }

  /// Gets the schemas that references name: an https URL, or a file in the mod directory.
  private sealed class Resolver(
      IFileSystem fs,
      Uri modDirectory,
      Func<string, CancellationToken, Task<byte[]>> get,
      CliCache? cache,
      CancellationToken cancellationToken) {
    public Uri Resolve(Uri baseUri, string reference) {
      if (reference.StartsWith("https://", StringComparison.Ordinal)) {
        return Uri.TryCreate(reference, UriKind.Absolute, out Uri? url)
            ? url
            : throw new ConfigSchemaException($"{reference} is not a URL.");
      }

      if (Uri.TryCreate(reference, UriKind.Absolute, out Uri? absolute)
          && absolute.Scheme != Uri.UriSchemeFile) {
        throw new ConfigSchemaException($"{reference} is neither an https URL nor a file.");
      }

      if (reference.StartsWith('/') || reference.StartsWith('\\') || reference.Contains(':')) {
        throw new ConfigSchemaException($"{reference} is not a relative reference.");
      }

      return new Uri(baseUri, reference);
    }

    /// The schema at a URI, for the registry: a file of the mod directory, or an https URL.
    public IBaseDocument Document(Uri uri, SchemaRegistry registry) {
      Uri location = new(uri.GetLeftPart(UriPartial.Query));
      byte[] bytes = location.Scheme switch {
        "https" => Https(location.AbsoluteUri),
        "file" => File(location),
        _ => throw new ConfigSchemaException(
            $"{uri} is neither an https URL nor a file of the mod."),
      };

      string text;
      try {
        text = _strictUtf8.GetString(bytes).TrimStart('﻿');
      }
      catch (DecoderFallbackException ex) {
        throw new ConfigSchemaException($"{location} is not UTF-8 text.", ex);
      }

      try {
        return JsonSchema.FromText(text, new BuildOptions { SchemaRegistry = registry }, location);
      }
      catch (Exception ex) when (ex is JsonException or JsonSchemaException
          or ArgumentException or InvalidOperationException or RefResolutionException) {
        throw new ConfigSchemaException($"{location} is not a JSON Schema: {ex.Message}", ex);
      }
    }

    private byte[] File(Uri uri) {
      // A file outside the mod directory, a directory or a file that is not there is not used.
      if (!modDirectory.IsBaseOf(uri)) {
        throw new ConfigSchemaException($"{uri.LocalPath} is not in the directory of the mod.");
      }

      string path = fs.Path.GetFullPath(uri.LocalPath);

      if (!fs.File.Exists(path)) {
        throw new ConfigSchemaException($"There is no file {path}.");
      }

      try {
        return fs.File.ReadAllBytes(path);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        throw new ConfigSchemaException($"Cannot read {path}: {ex.Message}", ex);
      }
    }

    /// The body of an HTTPS GET of the URL, kept in the cache; the cached one when the request
    /// fails (protocol/lip-userspace.7.scd, "Cache").
    private byte[] Https(string url) {
      string key = CliCache.HttpKey(url);
      try {
        byte[] body = get(url, cancellationToken).GetAwaiter().GetResult();
        if (cache is not null) {
          try {
            cache.PutFileAsync(key, body).GetAwaiter().GetResult();
          }
          catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // A schema that cannot be kept is used all the same.
          }
        }

        return body;
      }
      catch (Exception ex) when (ex is not OperationCanceledException
          || !cancellationToken.IsCancellationRequested) {
        if (cache?.TryGetFileAsync(key).GetAwaiter().GetResult() is { } cached) {
          try {
            return fs.File.ReadAllBytes(cached.FullName);
          }
          catch (Exception read) when (read is IOException or UnauthorizedAccessException) {
            // As if it were not cached.
          }
        }

        throw new ConfigSchemaException($"Cannot get {url}: {ex.Message}", ex);
      }
    }
  }
}

/// One error of the validation of a value: Key is the keyword and the place in the schema that
/// gave it.
internal sealed record ConfigIssue(string Key, string Message);

/// What the validation of a value against a schema gives at each location, a JSON Pointer (""
/// is the whole value).
internal sealed class ConfigReport {
  private readonly Dictionary<string, string> _titles = [];
  private readonly Dictionary<string, string> _descriptions = [];
  // The errors at each location, each with the keyword and the place in the schema that gave it.
  private readonly Dictionary<string, List<(string Key, string Message)>> _errors = [];

  private ConfigReport() {
  }

  /// The report of a value that has no schema: no titles, descriptions or errors.
  public static ConfigReport Empty { get; } = new();

  /// The title that the schema gives to the value at each location.
  public IReadOnlyDictionary<string, string> Titles => _titles;

  /// The description that the schema gives to the value at each location.
  public IReadOnlyDictionary<string, string> Descriptions => _descriptions;

  /// The errors at each location.
  public IReadOnlyDictionary<string, IReadOnlyList<ConfigIssue>> Errors =>
      _errors.ToDictionary(
          entry => entry.Key,
          entry => (IReadOnlyList<ConfigIssue>)[
            .. entry.Value.Select(e => new ConfigIssue(e.Key, e.Message)),
          ]);

  internal ConfigReport(EvaluationResults results) {
    foreach (EvaluationResults node in Flatten(results)) {
      string location = node.InstanceLocation.ToString();
      if (node.Annotations is { } annotations) {
        if (annotations.TryGetValue("title", out JsonElement title)
            && title.ValueKind == JsonValueKind.String) {
          _titles.TryAdd(location, title.GetString()!);
        }

        if (annotations.TryGetValue("description", out JsonElement description)
            && description.ValueKind == JsonValueKind.String) {
          _descriptions.TryAdd(location, description.GetString()!);
        }
      }

      if (node.Errors is { } errors) {
        foreach ((string keyword, string message) in errors) {
          if (!_errors.TryGetValue(location, out List<(string, string)>? list)) {
            _errors[location] = list = [];
          }

          list.Add(($"{node.EvaluationPath}/{keyword}", message));
        }
      }
    }
  }

  private static IEnumerable<EvaluationResults> Flatten(EvaluationResults results) {
    yield return results;
    foreach (EvaluationResults detail in results.Details ?? []) {
      foreach (EvaluationResults node in Flatten(detail)) {
        yield return node;
      }
    }
  }

  /// The title that the schema gives to the value at a location, or null.
  public string? Title(string location) => _titles.GetValueOrDefault(location);

  /// The description that the schema gives to the value at a location, or null.
  public string? Description(string location) => _descriptions.GetValueOrDefault(location);

  /// The errors at a location, and below it.
  public IEnumerable<string> ErrorsAtOrBelow(string location) =>
      Below(location).SelectMany(entry => entry.Value.Select(error => error.Message));

  /// Whether the validation gives an error at a location or below it.
  public bool HasErrorAtOrBelow(string location) => Below(location).Any();

  /// An error that this report gives at a location or below it, and before did not: why a
  /// change there is not taken. Null when there is none.
  public string? NewErrorAtOrBelow(ConfigReport before, string location) {
    foreach ((string at, List<(string Key, string Message)> errors) in Below(location)) {
      List<(string Key, string Message)> old = before._errors.GetValueOrDefault(at) ?? [];
      foreach ((string key, string message) in errors) {
        if (!old.Any(error => error.Key == key)) {
          return message;
        }
      }
    }

    return null;
  }

  private IEnumerable<KeyValuePair<string, List<(string Key, string Message)>>> Below(
      string location) =>
      _errors.Where(entry => entry.Key == location
          || entry.Key.StartsWith(location + "/", StringComparison.Ordinal));

  /// The JSON Pointer of a member of the value at a location, or of an element.
  public static string Child(string location, string member) =>
      location + JsonPointer.Create(member).ToString();

  public static string Child(string location, int index) =>
      location + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
