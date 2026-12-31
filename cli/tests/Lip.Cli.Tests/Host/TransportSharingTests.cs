using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Lip.Cli.Host;

namespace Lip.Cli.Tests.Host;

/// The HTTP connections that the commands of a daemon share, each command with the proxy
/// settings of its client (protocol/lip.1.scd, ENVIRONMENT; protocol/lip-daemon.1.scd).
public sealed class TransportSharingTests {
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private static LipEnvironment Environment(params (string Name, string Value)[] variables) =>
      new Invocation(Path.GetTempPath(), variables.ToDictionary(v => v.Name, v => v.Value)) {
        OpenStandardInput = () => Stream.Null,
        OpenStandardOutput = () => Stream.Null,
        OpenStandardError = () => Stream.Null,
      }.Environment;

  private static async Task<string> Get(LipEnvironment env, string url) {
    using HttpClient client = new(env.Transport, disposeHandler: false);
    return await client.GetStringAsync(url, Token);
  }

  [Fact]
  public async Task CommandsWithTheSameProxy_ReuseConnections() {
    using KeepAliveServer proxy = new("proxy");
    (string, string) setting = ("http_proxy", proxy.Url);

    Assert.Equal("proxy", await Get(Environment(setting), "http://one.invalid/"));
    Assert.Equal("proxy", await Get(Environment(setting, ("LANG", "C")), "http://two.invalid/"));

    Assert.Equal(2, proxy.Requests.Count);
    Assert.Equal(1, proxy.Connections);
  }

  [Fact]
  public async Task CommandsWithDifferentProxies_EachUseTheirOwn() {
    using KeepAliveServer first = new("first");
    using KeepAliveServer second = new("second");
    LipEnvironment a = Environment(("http_proxy", first.Url));
    LipEnvironment b = Environment(("http_proxy", second.Url));
    LipEnvironment c = Environment(("ALL_PROXY", second.Url));

    Assert.Equal("first", await Get(a, "http://one.invalid/"));
    Assert.Equal("second", await Get(b, "http://one.invalid/"));
    Assert.Equal("second", await Get(c, "http://one.invalid/"));
    Assert.Equal("first", await Get(a, "http://one.invalid/"));
  }

  [Fact]
  public async Task CommandsWithDifferentExceptions_EachUseTheirOwn() {
    using KeepAliveServer proxy = new("proxy");
    using KeepAliveServer direct = new("direct");
    (string, string) setting = ("http_proxy", proxy.Url);

    Assert.Equal("proxy", await Get(Environment(setting), direct.Url));
    Assert.Equal("direct", await Get(Environment(setting, ("no_proxy", "127.0.0.1")), direct.Url));
    Assert.Equal("direct", await Get(Environment(setting, ("NO_PROXY", "*")), direct.Url));
    Assert.Equal("proxy", await Get(Environment(setting), direct.Url));
  }

  [Fact]
  public async Task DisposingOneTransport_LeavesTheOthersWorking() {
    using KeepAliveServer proxy = new("proxy");
    (string, string) setting = ("http_proxy", proxy.Url);
    LipEnvironment a = Environment(setting);
    LipEnvironment b = Environment(setting);
    Assert.Equal("proxy", await Get(a, "http://one.invalid/"));

    a.Transport.Dispose();

    Assert.Equal("proxy", await Get(b, "http://one.invalid/"));
    Assert.Equal("proxy", await Get(Environment(setting), "http://one.invalid/"));
  }

  /// Answers every request with name, keeping connections open.
  private sealed class KeepAliveServer : IDisposable {
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _response;
    private int _connections;

    public KeepAliveServer(string name) {
      _response = Encoding.ASCII.GetBytes(
          $"HTTP/1.1 200 OK\r\nContent-Length: {name.Length}\r\n\r\n{name}");
      _listener.Start();
      Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
      _ = Accept();
    }

    public string Url { get; }

    public int Connections => Volatile.Read(ref _connections);

    public ConcurrentQueue<string> Requests { get; } = new();

    public void Dispose() {
      _stop.Cancel();
      _listener.Stop();
    }

    private async Task Accept() {
      try {
        while (true) {
          TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
          Interlocked.Increment(ref _connections);
          _ = Serve(client);
        }
      }
      catch (Exception ex) when (ex is OperationCanceledException or SocketException
          or ObjectDisposedException) {
      }
    }

    private async Task Serve(TcpClient client) {
      using (client) {
        try {
          NetworkStream stream = client.GetStream();
          using StreamReader reader = new(stream, Encoding.ASCII, leaveOpen: true);
          while (await reader.ReadLineAsync(_stop.Token) is { } line) {
            Requests.Enqueue(line);
            while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 }) {
            }

            await stream.WriteAsync(_response, _stop.Token);
          }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException
            or ObjectDisposedException) {
        }
      }
    }
  }
}
