// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.util.function.BooleanSupplier;

/**
 * The GitHub proxy (prot/config.toml.5.scd, {@code github_proxy}): a URI that GitHub requests are sent through, as the URI
 * followed by the whole URL of the request, such as {@code https://gh-proxy.org/https://github.com/owner/repo.git}.
 */
public final class GithubProxy {
    private GithubProxy() { throw new UnsupportedOperationException(); }

    /** A value that {@link #normalize} does not accept; its message is {@link #ERR_INVALID}. */
    public static final class InvalidException extends Exception {
        private InvalidException() { throw new UnsupportedOperationException(); }

        public String code() { throw new UnsupportedOperationException(); }
    }

    /**
     * The automatic proxy: the proxy of the GitHub requests when {@code github_proxy} is not configured and the user is
     * in mainland China ({@link Region}).
     */
    public static final String AUTOMATIC = "https://gh-proxy.org/https://github.com";

    /** {@link #AUTOMATIC}, under the name the launchers give it: the proxy their settings show and restore. */
    public static final String DEFAULT = "https://gh-proxy.org/https://github.com";

    /** The error code of {@link #normalize} for a value that is not an http or https URL with a host. */
    public static final String ERR_INVALID = "ERR_PKG_INVALID_GITHUB_PROXY";

    /**
     * The proxy that the GitHub requests go through: when {@code github_proxy} is configured, its value, where ""
     * sends them directly; when it is not, {@link #AUTOMATIC} when the user is in mainland China and "" otherwise.
     * {@code inMainlandChina} is asked only when it is not configured, such as {@code () -> Region.isMainlandChina(env)};
     * null is a host that does not tell, whose user is taken as not in mainland China.
     */
    public static String effective(String value, boolean configured, BooleanSupplier inMainlandChina) { throw new UnsupportedOperationException(); }

    /**
     * Validates and normalises a GitHub proxy that a user typed into a settings page, as the launchers do: white space
     * around it is trimmed; an empty value selects {@link #DEFAULT}; any other must be an absolute http or https URL
     * with a host, and its path loses its trailing {@code /}s; its scheme is written in lowercase (as the Go SDK
     * writes it).
     * <p>
     * It is a launcher's input rule, stricter than {@code github_proxy}: it accepts no empty value, which in
     * config.toml sends the requests directly. A program that writes config.toml validates with {@link #isValid}.
     */
    public static String normalize(String raw) throws InvalidException { throw new UnsupportedOperationException(); }

    /** Whether a string is a valid value of {@code github_proxy} (config.schema.toml): empty, or a URI. */
    public static boolean isValid(String value) { throw new UnsupportedOperationException(); }

    /**
     * A {@code github_proxy} value for a log: only its scheme and host, since its user info, path or query may carry
     * a token. {@code configured} false is a {@code github_proxy} that is not configured.
     */
    public static String describe(String value, boolean configured) { throw new UnsupportedOperationException(); }

    /**
     * The URL of a GitHub request to {@code url} sent through {@code proxy}; null when no proxy applies: the proxy is
     * null or empty, the request is not a GitHub request, or the result is the request's own URL.
     */
    public static String rewrite(String proxy, String url) { throw new UnsupportedOperationException(); }
}
