package org.levimc.lip.internal;

import java.net.URI;
import java.net.URISyntaxException;
import java.util.Locale;
import java.util.regex.Pattern;

import okhttp3.HttpUrl;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** Internal GitHub proxy logic shared by config, sources, and engine. */
public final class GithubProxyCore {
    /** What {@link #normalize} gives for a blank value. */
    public static final String DEFAULT = "https://gh-proxy.org/https://github.com";

    /** The characters that a URI (RFC 3986) may hold. */
    private static final Pattern URI_TEXT = Pattern.compile("[A-Za-z0-9\\-._~:/?#\\[\\]@!$&'()*+,;=%]*");
    /** The start of an http or https URL with a host, as config.schema.toml says it. */
    private static final Pattern HTTP_URL = Pattern.compile(
            "[Hh][Tt][Tt][Pp][Ss]?://([^/?#@]*@)?(\\[[0-9A-Fa-f:.]+\\]|[^/?#@:\\[\\]]+)(:[0-9]*)?([/?#]|\\z)");
    private static final Pattern SCHEME = Pattern.compile("[A-Za-z][A-Za-z0-9+.-]*:");
    private static final String[] ENDINGS = {"/https://github.com", "/github.com"};

    private GithubProxyCore() {
    }

    public static String normalize(String raw) throws LipException {
        String trimmed = raw == null ? "" : raw.trim();
        if (trimmed.isEmpty()) return DEFAULT;
        if (!isValid(trimmed)) throw invalid();
        URI u = URI.create(trimmed);
        String scheme = u.getScheme().toLowerCase(Locale.ROOT);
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

    /** Whether {@code value} is a valid github_proxy: empty, or an http or https URL with a host. */
    public static boolean isValid(String value) {
        if (value == null) return false;
        if (value.isEmpty()) return true;
        if (!URI_TEXT.matcher(value).matches() || !HTTP_URL.matcher(value).lookingAt()) return false;
        try {
            new URI(value);
        } catch (URISyntaxException e) {
            return false;
        }
        return HttpUrl.parse(value) != null; // what OkHttp refuses could not be requested
    }

    /** Names the proxy {@code value} in a message without its path and credentials. */
    public static String describe(String value) {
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
