// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Json.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Core that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using Tomlyn.Model;
using Tomlyn.Parsing;
using Tomlyn;

namespace Lip.Core.Json;

/// <summary>
/// Thrown when a TOML file is not a TOML document that represents a JSON value
/// (prot/lip-protocol.7.scd, "TOML file"). The message says what is wrong with the file, and where
/// when that is known; the caller names the file.
/// </summary>
public class TomlFormatException : FormatException {
  // No public constructor.
  internal TomlFormatException() => throw null!;
}

/// <summary>
/// TOML files (prot/lip-protocol.7.scd, "TOML file"): a TOML document in UTF-8, read as the JSON value
/// it represents, so that the code reading lip.toml and config.toml works on JSON values.
///
/// Reading: a table is an object, an array an array, a string a string, an integer or a float a
/// number, a boolean a boolean. A date-time, a date or a time, and the floats inf and nan, are
/// not valid.
///
/// Writing: the value must be an object without null. Members that are scalars, arrays without
/// tables, or empty objects come first as "key = value"; then each object member as a [table];
/// then each array of objects, at least one of which holds an object or an array of objects, as
/// an [[array of tables]]. Any other object is written as an inline table. The result reads back
/// as the same JSON value.
/// </summary>
public static partial class TomlJson {
  /// <summary>
  /// A value written inline, as after "key = ". Throws ArgumentException for null.
  /// </summary>
  public static string Inline(JsonNode value) => throw null!;

  /// <summary>
  /// A key as written in a TOML file: bare when it can be, quoted otherwise.
  /// </summary>
  public static string QuoteKey(string key) => throw null!;
}
