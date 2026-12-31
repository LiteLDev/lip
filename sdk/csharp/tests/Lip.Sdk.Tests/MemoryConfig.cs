using Lip.Sdk.Host;

namespace Lip.Sdk.Tests;

/// A host that stores its configuration in memory (IConfigProvider).
internal sealed class MemoryConfig : IConfigProvider {
  public Dictionary<string, string> User { get; init; } = [];

  public Dictionary<string, string> Workspace { get; init; } = [];

  /// What every call fails with, when given.
  public Exception? Failure { get; set; }

  /// Each call, as its name, its workspace, its key and its value, those that it has.
  public List<string> Calls { get; } = [];

  public Task<string?> GetAsync(
      string? workspace, string key, CancellationToken cancellationToken) =>
      Task.FromResult(Of(workspace, "get", key).GetValueOrDefault(key));

  public Task<IReadOnlyDictionary<string, string>> ListAsync(
      string? workspace, CancellationToken cancellationToken) =>
      Task.FromResult<IReadOnlyDictionary<string, string>>(Of(workspace, "list"));

  public Task SetAsync(
      string? workspace, string key, string value, CancellationToken cancellationToken) {
    Of(workspace, "set", key, value)[key] = value;
    return Task.CompletedTask;
  }

  public Task DeleteAsync(string? workspace, string key, CancellationToken cancellationToken) {
    Of(workspace, "delete", key).Remove(key);
    return Task.CompletedTask;
  }

  private Dictionary<string, string> Of(string? workspace, string call, params string[] rest) {
    Calls.Add(string.Join(' ', [call, workspace ?? "user", .. rest]));
    return Failure is not null ? throw Failure : workspace is null ? User : Workspace;
  }
}

/// A reporter that keeps the warnings.
internal sealed class WarningReporter : IReporter {
  public List<string> Warnings { get; } = [];

  public void Info(string message) { }

  public void Success(string message) { }

  public void Warning(string message) => Warnings.Add(message);

  public void Error(string message) { }

  public void Progress(Progress record) { }
}
