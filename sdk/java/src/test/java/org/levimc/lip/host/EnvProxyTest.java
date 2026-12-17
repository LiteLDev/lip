package org.levimc.lip.host;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Test;
import org.levimc.lip.internal.EnvProxy;

import java.net.InetSocketAddress;
import java.net.Proxy;
import java.net.URI;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.function.Function;

/** The proxy of the environment variables, as lip (sdk/csharp InvocationProxy) reads them. */
public class EnvProxyTest {
    private static Function<String, String> env(String... kv) {
        Map<String, String> m = new HashMap<>();
        for (int i = 0; i < kv.length; i += 2) m.put(kv[i], kv[i + 1]);
        return m::get;
    }

    private static String proxyFor(EnvProxy p, String url) {
        URI u = p.proxyFor(URI.create(url));
        return u == null ? null : u.toString();
    }

    @Test
    public void withoutAProxyRequestsGoDirectly() {
        assertNull(EnvProxy.read(env()));
        assertNull(EnvProxy.read(env("no_proxy", "*")));
        assertNull(EnvProxy.read(env("http_proxy", "", "HTTPS_PROXY", "")));
        assertNull(EnvProxy.read(env("http_proxy", "ftp://p:21", "all_proxy", "file:///x")));
    }

    @Test
    public void httpsUsesHttpsProxyElseAllProxyAndHttpUsesHttpProxyElseAllProxy() {
        EnvProxy p = EnvProxy.read(env("http_proxy", "h:1", "https_proxy", "http://s:2", "all_proxy", "socks5://a:3"));
        assertEquals("http://h:1", proxyFor(p, "http://example.com/"));
        assertEquals("http://s:2", proxyFor(p, "https://example.com/"));
        p = EnvProxy.read(env("all_proxy", "socks5h://a:3"));
        assertEquals("socks5h://a:3", proxyFor(p, "http://example.com/"));
        assertEquals("socks5h://a:3", proxyFor(p, "https://example.com/"));
        p = EnvProxy.read(env("http_proxy", "h:1"));
        assertNull(proxyFor(p, "https://example.com/"));
    }

    @Test
    public void lowercaseComesFirstAndAnEmptyOneFallsBackToUppercase() {
        EnvProxy p = EnvProxy.read(env("https_proxy", "l:1", "HTTPS_PROXY", "u:2", "http_proxy", "", "HTTP_PROXY", "U:3"));
        assertEquals("http://l:1", proxyFor(p, "https://x/"));
        assertEquals("http://U:3", proxyFor(p, "http://x/"));
        p = EnvProxy.read(env("https_proxy", "", "HTTPS_PROXY", "u:2", "ALL_PROXY", "a:4", "NO_PROXY", "x"));
        assertEquals("http://u:2", proxyFor(p, "https://y/"));
        assertNull(proxyFor(p, "https://x/"));
        assertEquals("http://a:4", proxyFor(p, "http://y/"));
    }

    @Test
    public void httpProxyUppercaseIsIgnoredInACgiProgram() {
        assertNull(EnvProxy.read(env("HTTP_PROXY", "u:1", "GATEWAY_INTERFACE", "CGI/1.1")));
        assertNull(EnvProxy.read(env("HTTP_PROXY", "u:1", "GATEWAY_INTERFACE", "")));
        assertEquals("http://u:1", proxyFor(EnvProxy.read(env("HTTP_PROXY", "u:1", "REQUEST_METHOD", "GET")), "http://x/"));
        assertEquals("http://l:1", proxyFor(EnvProxy.read(env("http_proxy", "l:1", "GATEWAY_INTERFACE", "CGI/1.1")), "http://x/"));
    }

    @Test
    public void onlyHttpHttpsAndSocksSchemesAreProxies() {
        assertNull(EnvProxy.read(env("http_proxy", "ftp://p:1")));
        assertNull(EnvProxy.read(env("http_proxy", "   ")));
        assertEquals("http://p:1", proxyFor(EnvProxy.read(env("http_proxy", "p:1")), "http://x/"));
        assertEquals("HTTPS://p:1", proxyFor(EnvProxy.read(env("http_proxy", "HTTPS://p:1")), "http://x/"));
        assertEquals("socks4a://p:1", proxyFor(EnvProxy.read(env("http_proxy", "socks4a://p:1")), "http://x/"));
    }

    @Test
    public void noProxyMatchesHostsAndDomains() {
        EnvProxy p = EnvProxy.read(env("all_proxy", "p:1", "no_proxy", " example.com , .dot.org,*.star.net,,LOCALHOST"));
        assertTrue(p.bypassed("example.com"));
        assertTrue(p.bypassed("a.EXAMPLE.com"));
        assertFalse(p.bypassed("notexample.com"));
        assertTrue(p.bypassed("dot.org"));
        assertTrue(p.bypassed("a.dot.org"));
        assertFalse(p.bypassed("xdot.org"));
        assertTrue(p.bypassed("star.net"));
        assertTrue(p.bypassed("a.star.net"));
        assertTrue(p.bypassed("localhost"));
        assertFalse(p.bypassed("other.com"));
        assertTrue(p.bypassed("b\u00fccher.example.com"));
        EnvProxy idn = EnvProxy.read(env("all_proxy", "p:1", "no_proxy", "xn--bcher-kva.de"));
        assertTrue(idn.bypassed("b\u00fccher.de"));
        assertTrue(EnvProxy.read(env("all_proxy", "p:1", "no_proxy", "a,*")).bypassed("anything"));
    }

    @Test
    public void selectGivesHttpOrSocksProxies() {
        EnvProxy p = EnvProxy.read(env("http_proxy", "h", "https_proxy", "socks5://s", "no_proxy", "direct.com"));
        List<Proxy> http = p.select(URI.create("http://x.com/"));
        assertEquals(Proxy.Type.HTTP, http.get(0).type());
        assertEquals(80, ((InetSocketAddress) http.get(0).address()).getPort());
        assertEquals("h", ((InetSocketAddress) http.get(0).address()).getHostString());
        List<Proxy> https = p.select(URI.create("https://x.com/"));
        assertEquals(Proxy.Type.SOCKS, https.get(0).type());
        assertEquals(1080, ((InetSocketAddress) https.get(0).address()).getPort());
        assertEquals(Proxy.NO_PROXY, p.select(URI.create("https://direct.com/")).get(0));
    }
}
