package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.fail;

import java.net.URI;
import java.util.LinkedHashMap;
import java.util.Map;

import org.junit.Test;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.GithubProxyCore;

/** config.toml(5), {@code github_proxy}, with the cases of sdk/go/config and sdk/go/githubproxy. */
public class GithubProxyTest {
    @Test
    public void effective() {
        boolean[] asked = new boolean[1];
        Object[][] cases = {
                {"configured wins outside China", "https://proxy.example", true, false, "https://proxy.example", false},
                {"configured wins in China", "https://proxy.example", true, true, "https://proxy.example", false},
                {"configured empty is direct, even in China", "", true, true, "", false},
                {"not configured in China is the automatic proxy", null, false, true, GithubProxyCore.AUTOMATIC, true},
                {"not configured outside China is direct", null, false, false, "", true},
        };
        for (Object[] c : cases) {
            asked[0] = false;
            boolean china = (Boolean) c[3];
            assertEquals((String) c[0], c[4], GithubProxyCore.effective((String) c[1], (Boolean) c[2], () -> {
                asked[0] = true;
                return china;
            }));
            assertEquals((String) c[0], c[5], asked[0]);
        }
        assertEquals("", GithubProxyCore.effective(null, false, null));
    }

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
        for (Map.Entry<String, String> c : ok.entrySet()) assertEquals(c.getKey(), c.getValue(), Config.normalizeGithubProxy(c.getKey()));
        for (String bad : new String[] {"github.bibk.top", "ftp://example.com", "https://", "https://a b/",
                "https://user@", "https://:8080/x", "mailto:a@b",
                "https://p.example:abc/", "https://[::1]:abc/", "https://[::1]x/"}) {
            try {
                Config.normalizeGithubProxy(bad);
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
        cases.put("socks5://127.0.0.1:1080", true);
        cases.put("example.com", false);
        cases.put("/home/user/proxy", false);
        cases.put("C:\\proxy", false);
        cases.put("https://exa mple.com", false);
        cases.put(" https://example.com", false);
        for (Map.Entry<String, Boolean> c : cases.entrySet()) assertEquals(c.getKey(), c.getValue(), Config.isValidGithubProxy(c.getKey()));
        assertEquals(false, Config.isValidGithubProxy(null));
    }

    @Test
    public void describe() {
        assertEquals("(not configured)", Config.describeGithubProxy("", false));
        assertEquals("(empty: GitHub is reached directly)", Config.describeGithubProxy("", true));
        assertEquals("https://proxy.example/...", Config.describeGithubProxy("https://user:token@proxy.example/secret?k=v", true));
        assertEquals("(a value that is not an absolute URL)", Config.describeGithubProxy("not a url", true));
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
            assertEquals(c[0] + " " + c[1], expected, Config.rewrite(c[0], URI.create(c[1])));
        }
        assertNull(GithubProxyCore.rewrite("https://p.example", "not a url"));
    }
}
