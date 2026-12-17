package org.levimc.lip.config;

import java.io.IOException;
import java.io.InterruptedIOException;
import java.net.URI;
import java.net.URISyntaxException;
import java.util.Locale;
import java.util.concurrent.TimeUnit;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.Environment;
import org.levimc.lip.internal.GithubProxyCore;

import okhttp3.Call;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;

/**
 * The reachability check of GitHub (lip-tui(1), "GitHub reachability"): an HTTPS GET of the references of the
 * repository of lip, directly or through a GitHub proxy, following redirects, which succeeds when the headers of a
 * response of status 2xx arrive in time. Nothing of the response is read or kept.
 */
final class GithubProbe {
    /** The URL of the request of the check. */
    public static final String PROBE_URL = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack";
    /** How long the check waits for the response, in milliseconds (lip-tui(1), "GitHub reachability"). */
    public static final long TIMEOUT_MILLIS = 10_000;

    private final OkHttpClient http;
    private final String userAgent;
    private final long timeoutMillis;

    /** A check with the HTTP client and the User-Agent of the host, waiting {@link #TIMEOUT_MILLIS}. */
    public GithubProbe(Environment env) {
        this(env.transport(), env.userAgent(), TIMEOUT_MILLIS);
    }

    /** A check that sends its request with {@code http} and {@code userAgent}, waiting {@code timeoutMillis}. */
    public GithubProbe(OkHttpClient http, String userAgent, long timeoutMillis) {
        this.http = http.newBuilder().followRedirects(true).followSslRedirects(true).build();
        this.userAgent = userAgent == null || userAgent.isEmpty() ? "lip" : userAgent;
        this.timeoutMillis = timeoutMillis;
    }

    /**
     * Checks that GitHub is reached: directly when {@code proxy} is null or empty, otherwise through it, a URI as
     * {@code github_proxy} is (config.toml(5)). Returns null when it is reached, otherwise why it is not, in English.
     * Throws InterruptedIOException when {@code cancel} (which may be null) fires.
     */
    public String check(String proxy, Cancel cancel) throws InterruptedIOException {
        String url = PROBE_URL;
        if (proxy != null && !proxy.isEmpty()) {
            if (!isHttpUrl(proxy)) return "'" + proxy + "' is not an http:// or https:// URL.";
            // Through the proxy only: a value that names no proxy is not checked directly instead.
            url = GithubProxyCore.rewrite(proxy, url);
            if (url == null) return "'" + proxy + "' names no GitHub proxy.";
        }
        Request request;
        try {
            request = new Request.Builder().url(url).header("User-Agent", userAgent).get().build();
        } catch (IllegalArgumentException e) {
            return "'" + proxy + "' is not an http:// or https:// URL.";
        }
        Call call = http.newCall(request);
        call.timeout().timeout(timeoutMillis, TimeUnit.MILLISECONDS);
        Cancel.Handle handle = cancel == null ? null : cancel.onCancel(call::cancel);
        try (Response response = call.execute()) {
            int status = response.code();
            return status >= 200 && status < 300 ? null : "GitHub answered with the HTTP status " + status + ".";
        } catch (IOException e) {
            if (cancel != null && cancel.isCancelled()) throw new InterruptedIOException("cancelled");
            if (e instanceof InterruptedIOException) {
                return String.format(Locale.ROOT, "No answer from GitHub within %s seconds.", seconds(timeoutMillis));
            }
            return "Could not connect to GitHub: " + (e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage());
        } finally {
            if (handle != null) handle.close();
        }
    }

    private static boolean isHttpUrl(String value) {
        try {
            URI u = new URI(value);
            String scheme = u.getScheme() == null ? "" : u.getScheme().toLowerCase(Locale.ROOT);
            return u.isAbsolute() && (scheme.equals("http") || scheme.equals("https"));
        } catch (URISyntaxException e) {
            return false;
        }
    }

    private static String seconds(long millis) {
        return millis % 1000 == 0 ? Long.toString(millis / 1000) : String.format(Locale.ROOT, "%.1f", millis / 1000.0);
    }
}
