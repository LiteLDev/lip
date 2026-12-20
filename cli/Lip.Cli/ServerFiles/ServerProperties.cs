using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lip.Sdk;

namespace Lip.Cli.Modules.ServerFiles;

/// What a value of server.properties may be, as the comment of its property says.
internal enum PropertyKind {
  /// "true" or "false".
  Boolean,

  /// One of the choices.
  Choice,

  /// An integer, between Min and Max when they are given.
  Integer,

  /// Any text.
  Text,
}

/// The type of a property: its kind, its choices and its bounds.
internal sealed record InternalPropertyType(
    PropertyKind Kind, IReadOnlyList<string> Choices, long? Min = null, long? Max = null) {
  public static readonly InternalPropertyType Text = new(PropertyKind.Text, []);

  /// Why value is not a value of this type, or null when it is one.
  public string? Check(string value) {
    switch (Kind) {
      case PropertyKind.Boolean when value is not ("true" or "false"):
        return "The value is \"true\" or \"false\".";
      case PropertyKind.Choice when !Choices.Contains(value):
        return "The value is one of " + string.Join(", ", Choices) + ".";
      case PropertyKind.Integer:
        if (!long.TryParse(
            value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)) {
          return "The value is an integer.";
        }

        if (number < (Min ?? long.MinValue) || number > (Max ?? long.MaxValue)) {
          string? min = Min?.ToString(CultureInfo.InvariantCulture);
          string? max = Max?.ToString(CultureInfo.InvariantCulture);
          return max is null ? $"The value is an integer, at least {min}."
              : min is null ? $"The value is an integer, at most {max}."
              : $"The value is an integer from {min} to {max}.";
        }

        return null;
      default:
        return value.Contains('\n') || value.Contains('\r') ? "The value is one line." : null;
    }
  }
}

/// A property of server.properties (protocol/lip-tui.1.scd, "Configuration"): a line that does not
/// start with '#' and contains '='.
internal sealed class ServerProperty {
  internal ServerProperty(
      int line, string key, string value, IReadOnlyList<string> comment, InternalPropertyType type) {
    Line = line;
    Key = key;
    Value = value;
    Original = value;
    Comment = comment;
    Type = type;
  }

  internal int Line { get; }

  public string Key { get; }

  /// The value, as the user changed it.
  public string Value { get; internal set; }

  /// The value read.
  public string Original { get; }

  /// The lines of the comment that follows the property in the file, without their '#'.
  public IReadOnlyList<string> Comment { get; }

  /// The type that the "Allowed values:" line of the comment gives, Text without one.
  public InternalPropertyType Type { get; }

  public bool Changed => Value != Original;
}

/// Parsed server.properties document (protocol/lip-sdk.3.scd, "serverfiles").
public sealed partial class ServerProperties {
  internal const string FileName = "server.properties";

  // The lines with their line breaks: concatenated, they are the file.
  private readonly List<string> _lines;
  private readonly List<ServerProperty> _properties;

  internal ServerProperties(List<string> lines, List<ServerProperty> properties) {
    _lines = lines;
    _properties = properties;
  }

  internal IReadOnlyList<ServerProperty> Properties => _properties;

  internal bool Changed => _properties.Any(p => p.Changed);

  internal static ServerProperties Parse(string text) {
    List<string> lines = [];
    int start = 0;
    while (start < text.Length) {
      int end = text.IndexOf('\n', start);
      end = end < 0 ? text.Length : end + 1;
      lines.Add(text[start..end]);
      start = end;
    }

    List<ServerProperty> properties = [];
    for (int i = 0; i < lines.Count; i++) {
      string content = Content(lines[i]);
      int equals = content.IndexOf('=', StringComparison.Ordinal);
      if (content.StartsWith('#') || equals < 0) {
        continue;
      }

      List<string> comment = [];
      for (int j = i + 1; j < lines.Count; j++) {
        string next = Content(lines[j]).TrimStart();
        if (!next.StartsWith('#')) {
          break;
        }

        comment.Add(next[1..].Trim());
      }

      string key = content[..equals].TrimStart('﻿').Trim();
      properties.Add(new ServerProperty(
          i, key, content[(equals + 1)..], comment, TypeOf(comment)));
    }

    return new ServerProperties(lines, properties);
  }

  public string? Get(string key) => Find(key)?.Value;

  internal ServerProperty? Find(string key) => _properties.FirstOrDefault(p => p.Key == key);

  /// Sets the value of the first property of the key; throws LipException when there is
  /// none, or the value is not of its type.
  public void Set(string key, string value) {
    ServerProperty property = Find(key)
        ?? throw new LipException(
            ErrorCodes.PkgInvalidArgument, $"There is no property {key}.");
    try {
      Set(property, value);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
  }

  /// Sets the value of a property of this file; throws ArgumentException when it is not of its
  /// type.
  internal void Set(ServerProperty property, string value) {
    if (property.Type.Check(value) is { } error) {
      throw new ArgumentException(error, nameof(value));
    }

    property.Value = value;
  }

  /// Gives a property back the value read, whatever its type.
  internal static void Reset(ServerProperty property) => property.Value = property.Original;

  /// The file with the values of the changed properties replaced, every other character kept.
  public string Serialize() {
    StringBuilder text = new();
    for (int i = 0; i < _lines.Count; i++) {
      ServerProperty? property = _properties.FirstOrDefault(p => p.Line == i && p.Changed);
      if (property is null) {
        text.Append(_lines[i]);
        continue;
      }

      string line = _lines[i];
      string content = Content(line);
      text.Append(content.AsSpan(0, content.IndexOf('=', StringComparison.Ordinal) + 1))
          .Append(property.Value)
          .Append(line.AsSpan(content.Length));
    }

    return text.ToString();
  }

  /// A line without its line break.
  private static string Content(string line) => line.TrimEnd('\n').TrimEnd('\r');

  /// The type that the "Allowed values:" line of a comment gives.
  internal static InternalPropertyType TypeOf(IReadOnlyList<string> comment) {
    string? allowed = comment
        .Select(line => AllowedRegex().Match(line))
        .FirstOrDefault(match => match.Success)?.Groups[1].Value.Trim();
    if (allowed is null) {
      return InternalPropertyType.Text;
    }

    List<string> quoted = [.. QuotedRegex().Matches(allowed).Select(m => m.Groups[1].Value)];
    string rest = QuotedRegex().Replace(allowed, "");
    if (quoted.Count == 0 && BareBooleanRegex().IsMatch(allowed)) {
      return new InternalPropertyType(PropertyKind.Boolean, ["true", "false"]);
    }

    if (quoted.Count >= 2 && ListRestRegex().IsMatch(rest)) {
      return quoted.Count == 2 && quoted.Contains("true") && quoted.Contains("false")
          ? new InternalPropertyType(PropertyKind.Boolean, ["true", "false"])
          : new InternalPropertyType(PropertyKind.Choice, quoted);
    }

    if (quoted.Count > 0) {
      return InternalPropertyType.Text;
    }

    if (RangeRegex().Match(allowed) is { Success: true } range) {
      return new InternalPropertyType(
          PropertyKind.Integer, [], Number(range.Groups[1].Value), Number(range.Groups[2].Value));
    }

    if (IntegerRegex().IsMatch(allowed)) {
      bool zero = NonNegativeRegex().IsMatch(allowed) || comment.Any(OrZeroRegex().IsMatch);
      long? min = AtLeastRegex().Match(allowed) is { Success: true } least
          ? Number(least.Groups[1].Success ? least.Groups[1].Value : least.Groups[2].Value)
          : zero ? 0
          : PositiveRegex().IsMatch(allowed) ? 1
          : null;
      long? max = AtMostRegex().Match(allowed) is { Success: true } most
          ? Number(most.Groups[1].Value)
          : null;
      return new InternalPropertyType(PropertyKind.Integer, [], min, max);
    }

    return InternalPropertyType.Text;
  }

  /// The number of a comment; null for one that is too large for the type, which then
  /// bounds nothing.
  private static long? Number(string text) =>
      long.TryParse(
          text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
          ? number
          : null;

  [GeneratedRegex(@"^Allowed values:(.*)$", RegexOptions.IgnoreCase)]
  private static partial Regex AllowedRegex();

  [GeneratedRegex("\"([^\"]*)\"")]
  private static partial Regex QuotedRegex();

  // What is left of a list of quoted choices: "a", "b", or "c".
  [GeneratedRegex(@"^[\s,.]*(or[\s,.]*)?$")]
  private static partial Regex ListRestRegex();

  [GeneratedRegex(@"^true,?\s+(or\s+)?false\.?$")]
  private static partial Regex BareBooleanRegex();

  // "Integers in the range [1, 65535]", "0-65535".
  [GeneratedRegex(@"^(?:Integers in the range\s*)?\[?\s*(-?\d+)\s*(?:,|-)\s*(-?\d+)\s*\]?\.?$",
      RegexOptions.IgnoreCase)]
  private static partial Regex RangeRegex();

  // "Any positive integer", "Any non-negative integer.", "Positive integer equal to 5 or
  // greater."; not "A positive integer ..., or "unlimited"", which has a quoted choice.
  [GeneratedRegex(@"\binteger\b", RegexOptions.IgnoreCase)]
  private static partial Regex IntegerRegex();

  [GeneratedRegex(@"\bnon-negative\b", RegexOptions.IgnoreCase)]
  private static partial Regex NonNegativeRegex();

  [GeneratedRegex(@"(?<!non-)\bpositive\b", RegexOptions.IgnoreCase)]
  private static partial Regex PositiveRegex();

  // "..., or 0 to disable limits", "If set to 0 or removed then ...".
  [GeneratedRegex(@"\b(?:or|set to)\s+0\b", RegexOptions.IgnoreCase)]
  private static partial Regex OrZeroRegex();

  // "at least 5", "equal to 5 or greater".
  [GeneratedRegex(
      @"\bat least\s+(-?\d+)\b|(-?\d+)\s+or\s+(?:greater|more|higher|above)\b",
      RegexOptions.IgnoreCase)]
  private static partial Regex AtLeastRegex();

  // "no greater than 2147483647", "at most 8".
  [GeneratedRegex(
      @"\b(?:no (?:greater|more|higher) than|at most)\s+(-?\d+)\b", RegexOptions.IgnoreCase)]
  private static partial Regex AtMostRegex();
}
