using System.Text.Json;

namespace Lip.Cli.Modules.Catalog;

/// The counts that a catalogue gives of a mod, such as its stars and its downloads.
internal static class CatalogCount {
  /// The largest double that is not above long.MaxValue is 2^63, which is above it: a count
  /// that large or larger is read as long.MaxValue.
  private const double _limit = 9223372036854775808.0;

  /// A count as index.json gives it (protocol/lip-catalog.7.scd, "Members"): a non-negative
  /// integer, whether or not it is written with a fraction or an exponent (3.0 is 3, and 1e2 is
  /// 100); null for a value that is negative, has a fraction or is not a number, which is read
  /// as if it were missing.
  public static long? Of(JsonElement value) {
    if (value.ValueKind != JsonValueKind.Number) {
      return null;
    }

    if (value.TryGetInt64(out long integer)) {
      return integer >= 0 ? integer : null;
    }

    return value.TryGetDouble(out double number)
        && double.IsFinite(number) && number >= 0 && Math.Floor(number) == number
        ? Saturate(number)
        : null;
  }

  /// A count as a source other than index.json gives it, such as the downloads of a project of
  /// CurseForge: a non-negative number, without its fraction; null for a value that is negative
  /// or is not a number.
  public static long? Floor(JsonElement value) =>
      value.ValueKind == JsonValueKind.Number
          && value.TryGetDouble(out double number)
          && double.IsFinite(number) && number >= 0
          ? Saturate(Math.Floor(number))
          : null;

  private static long Saturate(double integer) =>
      integer >= _limit ? long.MaxValue : (long)integer;
}
