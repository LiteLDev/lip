using System.Net.Http.Headers;
using System.Net.Sockets;
using Flurl.Http;

namespace Lip.Sdk.Internal.Infrastructure;

/// Limited retries of requests that a server answers with 429 or 503, and what tells that a
/// server could not be reached.
internal static class HttpRetry {
  public const int MaxRetries = 2;

  /// The wait before the first retry when the server names none; doubled for each later one.
  public static readonly TimeSpan Backoff = TimeSpan.FromMilliseconds(250);

  /// The longest wait before a retry, whatever Retry-After asks for.
  public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

  public static bool IsRetryable(int status) => status is 429 or 503;

  /// Sends a request, again a few times while the server answers 429 or 503, waiting as
  /// Retry-After asks within MaxWait.
  public static async Task<IFlurlResponse> Send(
      Func<Task<IFlurlResponse>> send, CancellationToken cancellationToken) {
    for (int attempt = 0; ; attempt++) {
      IFlurlResponse response = await send();
      if (attempt >= MaxRetries || !IsRetryable(response.StatusCode)) {
        return response;
      }

      TimeSpan wait = Wait(response.ResponseMessage.Headers.RetryAfter, attempt);
      RunTrace.Write("http", $"HTTP {response.StatusCode}: retrying in {wait.TotalMilliseconds:0} ms");
      response.Dispose();
      await Task.Delay(wait, cancellationToken);
    }
  }

  internal static TimeSpan Wait(RetryConditionHeaderValue? retryAfter, int attempt) {
    TimeSpan wait = retryAfter?.Delta
        ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow
            : Backoff * (1 << attempt));
    return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > MaxWait ? MaxWait : wait;
  }

  public static bool IsTimeout(Exception ex) {
    for (Exception? current = ex; current is not null; current = current.InnerException) {
      if (current is FlurlHttpTimeoutException or TimeoutException) {
        return true;
      }
    }

    return false;
  }

  /// Whether a request failed to connect or timed out.
  public static bool IsUnreachable(Exception ex) {
    if (IsTimeout(ex)) {
      return true;
    }

    for (Exception? current = ex; current is not null; current = current.InnerException) {
      if (current is HttpRequestException { StatusCode: not null }
          or FlurlHttpException { StatusCode: not null }) {
        return false;
      }

      if (current is FlurlHttpException or SocketException
          or HttpRequestException {
            HttpRequestError: HttpRequestError.ConnectionError
                or HttpRequestError.NameResolutionError
                or HttpRequestError.SecureConnectionError,
          }) {
        return true;
      }
    }

    return false;
  }

  /// Notes a failure of a request through the GitHub proxy for the rest of the operation.
  public static void ProxyFailed(Exception ex) {
    if (OperationScope.Current is { ProxyDown: false } scope && IsUnreachable(ex)) {
      scope.ProxyDown = true;
      RunTrace.Write("http", "The GitHub proxy cannot be reached: later requests go directly");
    }
  }

  public static bool SkipProxy => OperationScope.Current is { ProxyDown: true };
}
