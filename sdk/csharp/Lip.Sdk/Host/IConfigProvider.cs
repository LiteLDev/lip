namespace Lip.Sdk.Host;

/// Stores the configuration for the SDK (protocol/lip-sdk.3.scd, "Host interfaces"): of the user
/// when workspace is null, otherwise of the workspace at that absolute path. Must be safe to call
/// from several threads.
public interface IConfigProvider {
  /// The stored value of key, or null when it has none.
  Task<string?> GetAsync(string? workspace, string key, CancellationToken cancellationToken);

  /// The stored values by key.
  Task<IReadOnlyDictionary<string, string>> ListAsync(
      string? workspace, CancellationToken cancellationToken);

  Task SetAsync(string? workspace, string key, string value, CancellationToken cancellationToken);

  /// Removes the value of key, and succeeds when it has none.
  Task DeleteAsync(string? workspace, string key, CancellationToken cancellationToken);
}
