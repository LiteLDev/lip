using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Config;

/// Reads and changes the configuration of the two scopes, which the host stores
/// (protocol/lip-config.1.scd; protocol/config.toml.5.scd; protocol/lip-sdk.3.scd, "Host
/// interfaces", ConfigProvider).
public sealed class ConfigStore {
  internal static readonly IReadOnlyList<string> Languages = ["en", "zh-Hans", "zh-Hant"];
  internal const string RestartNever = "never";
  internal const string RestartOnFailure = "on-failure";

  private static readonly Key[] s_userKeys = [
    new(Config.GithubProxy, null, GithubProxyHelper.IsValid,
        "a URL prefix like https://example.com/, or empty to reach GitHub directly"),
    new(Config.Language, null, Languages.Contains, "en, zh-Hans or zh-Hant"),
    new(Config.RunHooks, "true", value => value is "true" or "false", "true or false"),
  ];

  private static readonly Key[] s_workspaceKeys = [
    new(Config.Restart, RestartNever, value => value is RestartNever or RestartOnFailure,
        $"{RestartNever} or {RestartOnFailure}"),
  ];

  private readonly IConfigProvider? _provider;
  private readonly IReporter? _reporter;
  private readonly string? _workspace;

  internal ConfigStore(IConfigProvider? provider, IReporter? reporter, string? workspace) {
    _provider = provider;
    _reporter = reporter;
    _workspace = string.IsNullOrWhiteSpace(workspace) ? null : Path.GetFullPath(workspace);
  }

  public async Task<string?> GetAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    Key configKey = CheckKey(key, scope);
    string? workspace = WorkspaceOf(scope);
    return ValueOf(
        configKey,
        _provider is null
            ? null
            : await Call(() => _provider.GetAsync(workspace, key, cancellationToken)));
  }

  public async Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    string? workspace = WorkspaceOf(scope);
    IReadOnlyDictionary<string, string>? stored = _provider is null
        ? null
        : await Call(() => _provider.ListAsync(workspace, cancellationToken));
    return [
      .. KeysOf(scope).Select(key =>
          new Setting(key.Name, ValueOf(key, stored?.GetValueOrDefault(key.Name)))),
    ];
  }

  public async Task SetAsync(
      Scope scope, string key, string value, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    Key configKey = CheckKey(key, scope);
    if (!configKey.IsValid(value)) {
      throw new LipException(
          key == Config.GithubProxy
              ? ErrorCodes.PkgInvalidGithubProxy
              : ErrorCodes.PkgInvalidArgument,
          $"'{value}' is not a valid value of {key}: expected {configKey.Expected}.");
    }

    string? workspace = WorkspaceOf(scope);
    IConfigProvider provider = RequireProvider();
    RunTrace.Write("config", $"setting {key}");
    await Call(async () => {
      await provider.SetAsync(workspace, key, value, cancellationToken);
      return true;
    });
  }

  public async Task DeleteAsync(
      Scope scope, string key, CancellationToken cancellationToken = default) {
    ThrowIfCancelled(cancellationToken);
    _ = CheckKey(key, scope);
    string? workspace = WorkspaceOf(scope);
    IConfigProvider provider = RequireProvider();
    RunTrace.Write("config", $"deleting {key}");
    await Call(async () => {
      await provider.DeleteAsync(workspace, key, cancellationToken);
      return true;
    });
  }

  private sealed record Key(
      string Name, string? Default, Func<string, bool> IsValid, string Expected);

  private static Key[] KeysOf(Scope scope) =>
      scope == Scope.Workspace ? s_workspaceKeys : s_userKeys;

  private static Key CheckKey(string key, Scope scope) {
    Key[] known = KeysOf(scope);
    if (known.FirstOrDefault(k => k.Name == key) is { } configKey) {
      return configKey;
    }

    bool workspace = scope == Scope.Workspace;
    string keys = (known.Length == 1 ? "whose only key is " : "whose keys are ")
        + string.Join(" and ", known.Select(k => k.Name));
    string hint = KeysOf(workspace ? Scope.User : Scope.Workspace).Any(k => k.Name == key)
        ? $" '{key}' belongs to the {(workspace ? "user" : "workspace")} configuration scope."
        : "";
    throw new LipException(
        ErrorCodes.PkgInvalidArgument,
        $"'{key}' is not a key of the {(workspace ? "workspace" : "user")} configuration, {keys}.{hint}");
  }

  private static void ThrowIfCancelled(CancellationToken cancellationToken) {
    if (cancellationToken.IsCancellationRequested) {
      throw new LipException(
          ErrorCodes.PkgTaskCancelled, "The use of the configuration was cancelled.");
    }
  }

  /// The workspace argument of the provider for a scope.
  private string? WorkspaceOf(Scope scope) =>
      scope == Scope.User
          ? null
          : _workspace ?? throw new LipException(
              ErrorCodes.PkgInvalidArgument,
              "Workspace configuration requires a workspace path.");

  private IConfigProvider RequireProvider() =>
      _provider ?? throw new LipException(
          ErrorCodes.PkgOperationFailed, "The host stores no configuration.");

  /// Calls the provider, whose failure is the host's own, a cancellation excepted
  /// (protocol/lip-sdk.3.scd, "Errors").
  private static async Task<T> Call<T>(Func<Task<T>> call) {
    try {
      return await call();
    }
    catch (OperationCanceledException ex) {
      throw new LipException(
          ErrorCodes.PkgTaskCancelled, "The use of the configuration was cancelled.", ex);
    }
  }

  /// The value of a key when the provider gives stored: its default when that is null or not
  /// valid, which is reported without the value, as it may hold credentials.
  private string? ValueOf(Key key, string? stored) {
    if (stored is not null) {
      if (key.IsValid(stored)) {
        return stored;
      }

      _reporter?.Warning(
          $"The configured value of {key.Name} is not valid and is ignored.");
    }

    return key.Default;
  }
}

/// Configuration scope: "user" or "workspace" (protocol/config.toml.5.scd).
public enum Scope {
  User,
  Workspace,
}

/// A configuration key and its effective value (null when unset without a default).
public sealed record Setting(string Key, string? Value);
