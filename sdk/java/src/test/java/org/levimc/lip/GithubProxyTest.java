package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.fail;

import java.net.URI;
import java.util.LinkedHashMap;
import java.util.Map;

import org.junit.Test;
import org.levimc.lip.internal.GithubProxyCore;

/** config.toml(5), {@code github_proxy}. */
public class GithubProxyTest {
    @Test
    public void normalize() throws Exception {
        Map<String, String> ok = new LinkedHashMap<>();
        ok.put("  ", GithubProxyCore.DEFAULT);
        ok.put("https://github.bibk.top", "https://github.bibk.top");
        ok.put("https://example.com/proxy///", "https://example.com/proxy");
        ok.put("http://127.0.0.1:8080", "http://127.0.0.1:8080");
        ok.put("https://gh-proxy.org", "https://gh-proxy.org");
        ok.put("https://v4.gh-proxy.org/", "https://v4.gh-proxy.org");
        ok.put("https://hk.gh-proxy.org/https://github.com/", "https://hk.gh-proxy.org/https://github.com");
        ok.put(" https://p.example/x/ ", "https://p.example/x");
        ok.put("HTTPS://P.example/x/", "https://P.example/x");
        ok.put("http://user:pw@p.example:8080/", "http://user:pw@p.example:8080");
        ok.put("http://[::1]:8080/p/", "http://[::1]:8080/p");
        for (Map.Entry<String, String> c : ok.entrySet()) assertEquals(c.getKey(), c.getValue(), Lip.normalizeGithubProxy(c.getKey()));
        for (String bad : new String[] {"github.bibk.top", "ftp://example.com", "https://", "https://a b/",
                "https://user@", "https://:8080/x", "mailto:a@b",
                "https://p.example:abc/", "https://[::1]:abc/", "https://[::1]x/"}) {
            try {
                Lip.normalizeGithubProxy(bad);
                fail(bad);
            } catch (LipException e) {
                assertEquals(ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY, e.code());
            }
        }
    }

    @Test
    public void isValid() {
        Map<String, Boolean> cases = new LinkedHashMap<>();
        cases.put("", true);
        cases.put("https://example.com/", true);
        cases.put("https://gh-proxy.org/https://github.com", true);
        cases.put("socks5://127.0.0.1:1080", false);
        cases.put("example.com", false);
        cases.put("/home/user/proxy", false);
        cases.put("C:\\proxy", false);
        cases.put("https://exa mple.com", false);
        cases.put(" https://example.com", false);
        for (Map.Entry<String, Boolean> c : cases.entrySet()) assertEquals(c.getKey(), c.getValue(), Lip.isValidGithubProxy(c.getKey()));
        assertEquals(false, Lip.isValidGithubProxy(null));
    }

    @Test
    public void describe() {
        assertEquals("https://proxy.example/...", GithubProxyCore.describe("https://user:token@proxy.example/secret?k=v"));
        assertEquals("(a value that is not an absolute URL)", GithubProxyCore.describe("not a url"));
    }

    @Test
    public void rewrite() {
        String[][] cases = {
                {"https://gh-proxy.org/https://github.com", "https://github.com/A/B.git", "https://gh-proxy.org/https://github.com/A/B.git"},
                {"https://gh-proxy.org", "https://github.com/A/B.git", "https://gh-proxy.org/https://github.com/A/B.git"},
                {"https://gh-proxy.org/", "https://github.com/A/B.git", "https://gh-proxy.org/https://github.com/A/B.git"},
                {"https://p.example/github.com", "https://GitHub.com/A/B.git", "https://p.example/https://GitHub.com/A/B.git"},
                {"https://p.example/HTTPS://GITHUB.COM/", "https://github.com/A", "https://p.example/https://github.com/A"},
                {"https://p.example/gh", "https://objects.githubusercontent.com/x?a=1", "https://p.example/gh/https://objects.githubusercontent.com/x?a=1"},
                {"https://p.example", "https://api.github.com/repos/A/B", "https://p.example/https://api.github.com/repos/A/B"},
                {"", "https://github.com/A/B.git", null},
                {null, "https://github.com/A/B.git", null},
                {"https://p.example", "https://example.com/A/B.git", null},
                {"https://p.example", "http://github.com/A/B.git", null},
                {"https://p.example", "https://notgithub.com/A", null},
                {"https://github.com", "https://github.com/A", null},
        };
        for (String[] c : cases) {
            URI expected = c[2] == null ? null : URI.create(c[2]);
            assertEquals(c[0] + " " + c[1], expected, Lip.rewriteGithubUrl(c[0], URI.create(c[1])));
        }
        assertNull(GithubProxyCore.rewrite("https://p.example", "not a url"));
    }
}
