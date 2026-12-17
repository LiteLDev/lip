using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.ModOrder;

/// Load order of mods of an instance (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd).
public static class ModOrder {
  /// Computes the mod load order for instance with optional preferred ordering
  /// (prot/lip-modorder.5.scd, "Writing").
  public static async Task<IReadOnlyList<string>> ComputeAsync(
      string instance,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(instance);
    try {
      return await ModLoadOrder.ComputeAsync(SdkTestHooks.FileSystemForPath(instance), instance, preferred, cancellationToken)
          ?? [];
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Computing mod order was cancelled.", ex);
    }
  }

  /// Computes and atomically writes mods/.load_order.json for instance
  /// (prot/lip-modorder.5.scd, "Writing").
  public static async Task WriteAsync(
      string instance,
      IReadOnlyList<string>? preferred = null,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(instance);
    try {
      await ModLoadOrder.WriteAsync(SdkTestHooks.FileSystemForPath(instance), instance, preferred, cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Writing mod order was cancelled.", ex);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  /// Reads the mod load order of instance (prot/lip-modorder.5.scd, "Reading").
  public static async Task<IReadOnlyList<string>> LoadAsync(
      string instance,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(instance);
    try {
      return await ModLoadOrder.LoadAsync(SdkTestHooks.FileSystemForPath(instance), instance, cancellationToken) ?? [];
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Loading mod order was cancelled.", ex);
    }
  }

  /// Reads legacy preferred mod ordering from modsDirectory (prot/lip-modorder.5.scd,
  /// "Preferred order").
  public static IReadOnlyList<string> LegacyPreferred(string modsDirectory) {
    ArgumentNullException.ThrowIfNull(modsDirectory);
    return ModLoadOrder.LegacyPreferred(SdkTestHooks.FileSystemForPath(modsDirectory), modsDirectory);
  }
}
