package org.levimc.lip.config;

import java.net.URI;
import java.net.URISyntaxException;
import java.util.Locale;
import java.util.function.BooleanSupplier;
import java.util.regex.Pattern;

/**
 * The GitHub proxy (config.toml(5), {@code github_proxy}): a URI that GitHub requests are sent through, as the URI
 * followed by the whole URL of the request, such as {@code https://gh-proxy.org/https://github.com/owner/repo.git}.
 */
public final class GithubProxy {
    /**
     * The automatic proxy: the proxy of the GitHub requests when {@code github_proxy} is not configured and the user is
     * in mainland China ({@link Region}).
     */
    public static final String AUTOMATIC = "https://gh-proxy.org/https://github.com";
    /** {@link #AUTOMATIC}, under the name the launchers give it: the proxy their settings show and restore. */
    public static final String DEFAULT = AUTOMATIC;
    /** The error code of {@link #normalize} for a value that is not an http or https URL with a host. */
    public static final String ERR_INVALID = "ERR_PKG_INVALID_GITHUB_PROXY";

    /** The syntax of a URI (RFC 3986) as the format "uri" of config.schema.toml checks it. */
    private static final Pattern URI_SYNTAX = Pattern.compile("[A-Za-z][A-Za-z0-9+.-]*:[A-Za-z0-9\\-._~:/?#\\[\\]@!$&'()*+,;=%]*");
    /** The scheme of an absolute URI, with its ':'. */
    private static final Pattern SCHEME = Pattern.compile("[A-Za-z][A-Za-z0-9+.-]*:");
    /** Endings of a value that it is read without (config.toml(5), {@code github_proxy}). */
    private static final String[] ENDINGS = {"/https://github.com", "/github.com"};

    private GithubProxy() {
    }

    /** A value that {@link #normalize} does not accept; its message is {@link #ERR_INVALID}. */
    public static final class InvalidException extends Exception {
        private final String code = ERR_INVALID;

        public String code() {
            return code;
        }

        InvalidException() {
            super(ERR_INVALID);
        }
    }

    /**
     * The proxy that the GitHub requests go through: when {@code github_proxy} is configured, its value, where ""
     * sends them directly; when it is not, {@link #AUTOMATIC} when the user is in mainland China and "" otherwise.
     * {@code inMainlandChina} is asked only when it is not configured, such as {@code () -> Region.isMainlandChina(env)};
     * null is a host that does not tell, whose user is taken as not in mainland China.
     */
    public static String effective(String value, boolean configured, BooleanSupplier inMainlandChina) {
        if (configured) return value == null ? "" : value;
        return inMainlandChina != null && inMainlandChina.getAsBoolean() ? AUTOMATIC : "";
    }

    /**
     * Validates and normalises a GitHub proxy that a user typed into a settings page, as the launchers do: white space
     * around it is trimmed; an empty value selects {@link #DEFAULT}; any other must be an absolute http or https URL
     * with a host, and its path loses its trailing {@code /}s; its scheme is written in lowercase (as the Go SDK
     * writes it).
     * <p>
     * It is a launcher's input rule, stricter than {@code github_proxy}: it accepts no empty value, which in
     * config.toml sends the requests directly. A program that writes config.toml validates with {@link #isValid}.
     */
    public static String normalize(String raw) throws InvalidException {
        String trimmed = raw == null ? "" : raw.trim();
        if (trimmed.isEmpty()) return DEFAULT;
        URI u;
        try {
            u = new URI(trimmed);
        } catch (URISyntaxException e) {
            throw new InvalidException();
        }
        String scheme = u.getScheme() == null ? "" : u.getScheme().toLowerCase(Locale.ROOT);
        if (!u.isAbsolute() || u.getRawAuthority() == null || hostOfAuthority(u.getRawAuthority()).isEmpty()
                || !(scheme.equals("http") || scheme.equals("https"))) {
            throw new InvalidException();
        }
        String path = u.getRawPath() == null ? "" : u.getRawPath();
        int end = path.length();
        while (end > 0 && path.charAt(end - 1) == '/') end--;
        StringBuilder b = new StringBuilder(scheme).append("://").append(u.getRawAuthority()).append(path, 0, end);
        if (u.getRawQuery() != null) b.append('?').append(u.getRawQuery());
        if (u.getRawFragment() != null) b.append('#').append(u.getRawFragment());
        return b.toString();
    }

    /** The host of an authority: without its user info and its port; "" for none or a port that is not a number. */
    private static String hostOfAuthority(String authority) {
        String host = authority.substring(authority.lastIndexOf('@') + 1);
        boolean ipv6 = host.startsWith("[");
        int end = ipv6 ? host.indexOf(']') : -1;
        if (ipv6 && end < 2) return "";
        int colon = ipv6 ? (host.length() > end + 1 ? end + 1 : -1) : host.lastIndexOf(':');
        if (colon < 0) return host;
        if (host.charAt(colon) != ':') return "";
        String port = host.substring(colon + 1);
        for (int i = 0; i < port.length(); i++) if (port.charAt(i) < '0' || port.charAt(i) > '9') return "";
        return host.substring(0, colon);
    }

    /** Whether a string is a valid value of {@code github_proxy} (config.schema.toml): empty, or a URI. */
    public static boolean isValid(String value) {
        return value != null && (value.isEmpty() || isUri(value));
    }

    /** Whether a string is an absolute URI (RFC 3986), as the format "uri" of the schemas requires. */
    public static boolean isUri(String value) {
        if (value == null || !URI_SYNTAX.matcher(value).matches()) return false;
        try {
            return new URI(value).isAbsolute();
        } catch (URISyntaxException e) {
            return false;
        }

    }

    /**
     * A {@code github_proxy} value for a log: only its scheme and host, since its user info, path or query may carry
     * a token. {@code configured} false is a {@code github_proxy} that is not configured.
     */
    public static String describe(String value, boolean configured) {
        if (!configured) return "(not configured)";
        if (value == null || value.isEmpty()) return "(empty: GitHub is reached directly)";
        try {
            URI u = new URI(value);
            if (u.isAbsolute() && u.getRawAuthority() != null && !u.getRawAuthority().isEmpty()) {
                return u.getScheme() + "://" + (u.getHost() != null ? u.getHost() : u.getRawAuthority()) + "/...";
            }
        } catch (URISyntaxException e) {
            // described below
        }
        return "(a value that is not an absolute URL)";
    }

    /**
     * Whether a request to {@code url} is a GitHub request: an HTTPS request whose host is {@code github.com}, or ends
     * with {@code .github.com} or {@code .githubusercontent.com}.
     */
    public static boolean isGithub(String url) {
        try {
            URI u = new URI(url);
            if (!"https".equalsIgnoreCase(u.getScheme()) || u.getHost() == null) return false;
            String host = u.getHost().toLowerCase(Locale.ROOT);
            return host.equals("github.com") || host.endsWith(".github.com") || host.endsWith(".githubusercontent.com");
        } catch (URISyntaxException e) {
            return false;
        }

    }

    /** What the URL of a request is appended to: {@code proxy} without a trailing "/" and an ending, followed by "/". */
    public static String prefix(String proxy) {
        String value = proxy.trim();
        if (value.endsWith("/")) value = value.substring(0, value.length() - 1);
        for (String ending : ENDINGS) {
            if (value.length() >= ending.length()
                    && value.regionMatches(true, value.length() - ending.length(), ending, 0, ending.length())) {
                value = value.substring(0, value.length() - ending.length());
                break;
            }
        }
        return value + "/";
    }

    /** The host of an absolute URI, with its port: what follows "//" after its scheme, up to "/", "?" or "#"; "" for none. */
    private static String host(String uri) {
        String rest = uri.substring(uri.indexOf(':') + 1);
        if (!rest.startsWith("//")) return "";
        rest = rest.substring(2);
        int end = rest.length();
        for (char c : new char[] {'/', '?', '#'}) {
            int i = rest.indexOf(c);
            if (i >= 0) end = Math.min(end, i);
        }
        String authority = rest.substring(0, end);
        return authority.substring(authority.lastIndexOf('@') + 1);
    }

    /**
     * The URL of a GitHub request to {@code url} sent through {@code proxy}; null when no proxy applies: the proxy is
     * null or empty, the request is not a GitHub request, or the result is the request's own URL.
     */
    public static String rewrite(String proxy, String url) {
        if (proxy == null || proxy.trim().isEmpty() || !isGithub(url)) return null;
        String prefix = prefix(proxy);
        // A value that is only an ending, such as "https://github.com", names no proxy: it has a scheme, but no host.
        if (SCHEME.matcher(prefix).lookingAt() && host(prefix).isEmpty()) return null;
        String proxied = prefix + url;
        return proxied.equals(url) ? null : proxied;
    }
}
