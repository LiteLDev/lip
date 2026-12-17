package org.levimc.lip.internal;

import java.net.URI;
import java.net.URISyntaxException;
import java.util.Locale;
import java.util.function.BooleanSupplier;
import java.util.regex.Pattern;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** Internal GitHub proxy logic shared by config, sources, and engine. */
public final class GithubProxyCore {
    public static final String AUTOMATIC = "https://gh-proxy.org/https://github.com";
    public static final String DEFAULT = AUTOMATIC;

    private static final Pattern URI_SYNTAX = Pattern.compile("[A-Za-z][A-Za-z0-9+.-]*:[A-Za-z0-9\\-._~:/?#\\[\\]@!$&'()*+,;=%]*");
    private static final Pattern SCHEME = Pattern.compile("[A-Za-z][A-Za-z0-9+.-]*:");
    private static final String[] ENDINGS = {"/https://github.com", "/github.com"};

    private GithubProxyCore() {
    }

    public static String effective(String value, boolean configured, BooleanSupplier inMainlandChina) {
        if (configured) return value == null ? "" : value;
        return inMainlandChina != null && inMainlandChina.getAsBoolean() ? AUTOMATIC : "";
    }

    public static String normalize(String raw) throws LipException {
        String trimmed = raw == null ? "" : raw.trim();
        if (trimmed.isEmpty()) return DEFAULT;
        URI u;
        try {
            u = new URI(trimmed);
        } catch (URISyntaxException e) {
            throw invalid();
        }
        String scheme = u.getScheme() == null ? "" : u.getScheme().toLowerCase(Locale.ROOT);
        if (!u.isAbsolute() || u.getRawAuthority() == null || hostOfAuthority(u.getRawAuthority()).isEmpty()
                || !(scheme.equals("http") || scheme.equals("https"))) {
            throw invalid();
        }
        String path = u.getRawPath() == null ? "" : u.getRawPath();
        int end = path.length();
        while (end > 0 && path.charAt(end - 1) == '/') end--;
        StringBuilder b = new StringBuilder(scheme).append("://").append(u.getRawAuthority()).append(path, 0, end);
        if (u.getRawQuery() != null) b.append('?').append(u.getRawQuery());
        if (u.getRawFragment() != null) b.append('#').append(u.getRawFragment());
        return b.toString();
    }

    private static LipException invalid() {
        return new LipException(ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY, ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY);
    }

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

    public static boolean isValid(String value) {
        return value != null && (value.isEmpty() || isUri(value));
    }

    public static boolean isUri(String value) {
        if (value == null || !URI_SYNTAX.matcher(value).matches()) return false;
        try {
            return new URI(value).isAbsolute();
        } catch (URISyntaxException e) {
            return false;
        }
    }

    public static String describe(String value, boolean configured) {
        if (!configured) return "(not configured)";
        if (value == null || value.isEmpty()) return "(empty: GitHub is reached directly)";
        try {
            URI u = new URI(value);
            if (u.isAbsolute() && u.getRawAuthority() != null && !u.getRawAuthority().isEmpty()) {
                return u.getScheme() + "://" + (u.getHost() != null ? u.getHost() : u.getRawAuthority()) + "/...";
            }
        } catch (URISyntaxException e) {
        }
        return "(a value that is not an absolute URL)";
    }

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

    public static String rewrite(String proxy, String url) {
        if (proxy == null || proxy.trim().isEmpty() || !isGithub(url)) return null;
        String prefix = prefix(proxy);
        if (SCHEME.matcher(prefix).lookingAt() && host(prefix).isEmpty()) return null;
        String proxied = prefix + url;
        return proxied.equals(url) ? null : proxied;
    }

    public static URI rewrite(String proxy, URI url) {
        if (url == null) return null;
        String rewritten = rewrite(proxy, url.toString());
        if (rewritten == null) return null;
        try {
            return new URI(rewritten);
        } catch (URISyntaxException e) {
            return null;
        }
    }
}
