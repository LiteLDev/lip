using Flurl;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Resolution;

namespace Lip.Sdk.Internal.Engine;

/// What one operation read of the network that may change: version tags and the like.
internal sealed record EngineSession(ArchiveMemory Archives, ResolverCache Resolver) {
  public EngineSession() : this(new ArchiveMemory(), new ResolverCache()) {
  }
}

/// What the engines of a LipClient share, githubProxy being "" for none. Version tags and other
/// changeable answers are reused only within one operation, and from the last plan by the next
/// operation on its workspace.
internal sealed class EngineNetwork(string githubProxy, HostEnvironment environment) {
  /// How long the answers of a plan may serve the next operation.
  private static readonly TimeSpan s_planLifetime = TimeSpan.FromMinutes(2);

  private readonly Lock _lock = new();
  private (string Workspace, EngineSession Session, long At)? _planned;

  public Url? GithubProxy { get; } = UrlOf(githubProxy);

  public GitRemoteClient Git { get; } =
      new(UrlOf(githubProxy), GitObjectCache.Shared, environment);

  /// What the last plan read, once, if it was for workspace.
  public EngineSession? Take(string workspace) {
    lock (_lock) {
      if (_planned is not { } planned || planned.Workspace != workspace) {
        return null;
      }

      _planned = null;
      return Environment.TickCount64 - planned.At < s_planLifetime.TotalMilliseconds
          ? planned.Session
          : null;
    }
  }

  public void Keep(string workspace, EngineSession session) {
    lock (_lock) {
      _planned = (workspace, session, Environment.TickCount64);
    }
  }

  private static Url? UrlOf(string proxy) => proxy.Length == 0 ? null : Url.Parse(proxy);
}
