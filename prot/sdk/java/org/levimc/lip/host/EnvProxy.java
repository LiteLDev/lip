// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.io.IOException;
import java.net.Proxy;
import java.net.ProxySelector;
import java.net.SocketAddress;
import java.net.URI;
import java.util.List;
import java.util.function.Function;

import okhttp3.Authenticator;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.Route;

/**
 * The proxy that the environment variables {@code http_proxy}, {@code https_proxy}, {@code all_proxy} and
 * {@code no_proxy}, or their uppercase names, name, read as lip reads them: an https URL goes through
 * {@code https_proxy}, any other through {@code http_proxy}, each else through {@code all_proxy}, unless
 * {@code no_proxy} names its host (prot/lip.1.scd, ENVIRONMENT). The user name and password of the URL of a proxy
 * answer its {@code 407} ({@link #authenticate}).
 * <p>
 * The variables are read through a function that the host gives, such as {@link Environment#getenv}; the SDK reads no
 * proxy of the system: a host that has one gives an {@link Environment#http} client with it.
 */
public final class EnvProxy extends ProxySelector implements Authenticator {
    private EnvProxy() { throw new UnsupportedOperationException(); }

    /** The proxy that the variables of {@code env} name; null when they name no valid one (requests go directly). */
    public static EnvProxy read(Function<String, String> env) { throw new UnsupportedOperationException(); }

    /** The proxy URL for the destination {@code uri}, or null when it is sent directly. */
    public URI proxyFor(URI uri) { throw new UnsupportedOperationException(); }

    @Override
    public List<Proxy> select(URI uri) { throw new UnsupportedOperationException(); }

    @Override
    public void connectFailed(URI uri, SocketAddress sa, IOException ioe) { throw new UnsupportedOperationException(); }

    /** Answers a {@code 407} of an HTTP proxy with the user name and password of its URL, once. */
    @Override
    public Request authenticate(Route route, Response response) { throw new UnsupportedOperationException(); }
}
