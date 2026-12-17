package org.levimc.lip.internal;

import java.io.IOException;
import java.net.IDN;
import java.net.InetSocketAddress;
import java.net.Proxy;
import java.net.ProxySelector;
import java.net.SocketAddress;
import java.net.URI;
import java.net.URISyntaxException;
import java.net.URLDecoder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Locale;
import java.util.function.Function;

import okhttp3.Authenticator;
import okhttp3.Credentials;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.Route;

/**
 * Internal implementation of environment proxy resolution (lip(1), ENVIRONMENT).
 */
public final class EnvProxy extends ProxySelector implements Authenticator {
    private static final List<Proxy> DIRECT = Collections.singletonList(Proxy.NO_PROXY);

    final URI http, https, all;
    private final List<String> bypass;

    private EnvProxy(URI http, URI https, URI all, List<String> bypass) {
        this.http = http;
        this.https = https;
        this.all = all;
        this.bypass = bypass;
    }

    public static EnvProxy read(Function<String, String> env) {
        String http = nonEmpty(env.apply("http_proxy"));
        if (http == null && env.apply("GATEWAY_INTERFACE") == null) http = env.apply("HTTP_PROXY");
        URI httpProxy = parse(http), httpsProxy = parse(variable(env, "https_proxy")), allProxy = parse(variable(env, "all_proxy"));
        if (httpProxy == null && httpsProxy == null && allProxy == null) return null;
        List<String> bypass = new ArrayList<>();
        String noProxy = variable(env, "no_proxy");
        if (noProxy != null) {
            for (String entry : noProxy.split(",", -1)) {
                entry = entry.trim();
                if (!entry.isEmpty()) bypass.add(entry);
            }
        }
        return new EnvProxy(httpProxy, httpsProxy, allProxy, bypass);
    }

    private static String variable(Function<String, String> env, String name) {
        String lower = nonEmpty(env.apply(name));
        return lower != null ? lower : nonEmpty(env.apply(name.toUpperCase(Locale.ROOT)));
    }

    private static String nonEmpty(String s) {
        return s == null || s.isEmpty() ? null : s;
    }

    static URI parse(String value) {
        if (value == null || value.trim().isEmpty()) return null;
        String url = value.contains("://") ? value : "http://" + value;
        try {
            URI u = new URI(url.trim());
            String scheme = u.getScheme() == null ? "" : u.getScheme().toLowerCase(Locale.ROOT);
            boolean ok = scheme.equals("http") || scheme.equals("https") || scheme.startsWith("socks");
            return ok && u.getHost() != null && !u.getHost().isEmpty() ? u : null;
        } catch (URISyntaxException e) {
            return null;
        }
    }

    public URI proxyFor(URI uri) {
        String host = uri.getHost();
        if (host == null || bypassed(host)) return null;
        boolean secure = "https".equalsIgnoreCase(uri.getScheme());
        URI p = secure ? https : http;
        return p != null ? p : all;
    }

    public boolean bypassed(String host) {
        if (host.startsWith("[") && host.endsWith("]")) host = host.substring(1, host.length() - 1);
        try {
            host = IDN.toASCII(host);
        } catch (IllegalArgumentException ignored) {
        }
        String h = host.toLowerCase(Locale.ROOT);
        for (String entry : bypass) {
            if (entry.equals("*")) return true;
            int i = 0;
            while (i < entry.length() && entry.charAt(i) == '*') i++;
            String domain = entry.substring(i).toLowerCase(Locale.ROOT);
            boolean match = domain.startsWith(".")
                    ? h.endsWith(domain) || h.equals(domain.substring(1))
                    : h.equals(domain) || h.endsWith("." + domain);
            if (match) return true;
        }
        return false;
    }

    @Override
    public List<Proxy> select(URI uri) {
        if (uri == null) throw new IllegalArgumentException("uri");
        URI p = proxyFor(uri);
        if (p == null) return DIRECT;
        String scheme = p.getScheme().toLowerCase(Locale.ROOT);
        boolean socks = scheme.startsWith("socks");
        int port = p.getPort() >= 0 ? p.getPort() : socks ? 1080 : scheme.equals("https") ? 443 : 80;
        return Collections.singletonList(new Proxy(socks ? Proxy.Type.SOCKS : Proxy.Type.HTTP,
                InetSocketAddress.createUnresolved(p.getHost(), port)));
    }

    @Override
    public void connectFailed(URI uri, SocketAddress sa, IOException ioe) {
    }

    @Override
    public Request authenticate(Route route, Response response) {
        if (response.code() != 407 || response.request().header("Proxy-Authorization") != null) return null;
        SocketAddress sa = route == null ? null : route.proxy().address();
        if (!(sa instanceof InetSocketAddress)) return null;
        InetSocketAddress address = (InetSocketAddress) sa;
        for (URI candidate : new URI[] {http, https, all}) {
            if (candidate == null || candidate.getRawUserInfo() == null) continue;
            int port = candidate.getPort() >= 0 ? candidate.getPort()
                    : candidate.getScheme().equalsIgnoreCase("https") ? 443 : 80;
            if (candidate.getHost().equalsIgnoreCase(address.getHostString()) && port == address.getPort()) {
                String[] parts = candidate.getRawUserInfo().split(":", 2);
                String user = unescape(parts[0]), password = parts.length > 1 ? unescape(parts[1]) : "";
                return response.request().newBuilder()
                        .header("Proxy-Authorization", Credentials.basic(user, password, StandardCharsets.UTF_8)).build();
            }
        }
        return null;
    }

    private static String unescape(String s) {
        try {
            return URLDecoder.decode(s.replace("+", "%2B"), "UTF-8");
        } catch (java.io.UnsupportedEncodingException | IllegalArgumentException e) {
            return s;
        }
    }
}
