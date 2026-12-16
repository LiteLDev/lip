// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.io.InterruptedIOException;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.host.Environment;

import okhttp3.OkHttpClient;

/**
 * The reachability check of GitHub (prot/lip-tui.1.scd, "GitHub reachability"): an HTTPS GET of the references of the
 * repository of lip, directly or through a GitHub proxy, following redirects, which succeeds when the headers of a
 * response of status 2xx arrive in time. Nothing of the response is read or kept.
 */
public final class GithubProbe {
    /** The URL of the request of the check. */
    public static final String PROBE_URL = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack";

    /** How long the check waits for the response, in milliseconds (prot/lip-tui.1.scd, "GitHub reachability"). */
    public static final long TIMEOUT_MILLIS = 10000;

    /** A check with the HTTP client and the User-Agent of the host, waiting {@link #TIMEOUT_MILLIS}. */
    public GithubProbe(Environment env) { throw new UnsupportedOperationException(); }

    /** A check that sends its request with {@code http} and {@code userAgent}, waiting {@code timeoutMillis}. */
    public GithubProbe(OkHttpClient http, String userAgent, long timeoutMillis) { throw new UnsupportedOperationException(); }

    /**
     * Checks that GitHub is reached: directly when {@code proxy} is null or empty, otherwise through it, a URI as
     * {@code github_proxy} is (prot/config.toml.5.scd). Returns null when it is reached, otherwise why it is not, in
     * English. Throws InterruptedIOException when {@code cancel} (which may be null) fires.
     */
    public String check(String proxy, Cancel cancel) throws InterruptedIOException { throw new UnsupportedOperationException(); }
}
