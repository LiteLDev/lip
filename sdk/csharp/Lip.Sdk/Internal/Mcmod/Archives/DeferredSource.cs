using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk.Internal.Mcmod;

/// A source that is opened on first use. Installed packages are rebuilt from the lock without
/// touching their archives; the archive is only opened (and its identity verified,
/// protocol/lip-workspace.7.scd, "Operations") when something reads it, e.g. a relative ref of an
/// installed package's install edge.
internal class DeferredSource(Func<Task<ISource>> open) : ISource {
  private readonly Lazy<Task<ISource>> _source = new(open);

  public IEnumerable<string> Keys => Task.Run(GetSource).GetAwaiter().GetResult().Keys;

  public async Task<Stream> OpenRead(string key) => await (await GetSource()).OpenRead(key);

  public async Task Prefetch(IEnumerable<string> keys) => await (await GetSource()).Prefetch(keys);

  /// The source, opened now unless it is.
  public Task<ISource> Opened() => GetSource();

  /// The source when it has been opened; null otherwise.
  public ISource? IfOpened =>
      _source.IsValueCreated && _source.Value.IsCompletedSuccessfully ? _source.Value.Result : null;

  private Task<ISource> GetSource() => _source.Value;
}
