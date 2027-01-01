package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import okhttp3.OkHttpClient;
import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.internal.engine.TestHttps;

import java.net.URI;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.concurrent.CopyOnWriteArrayList;

/** {@link Lip#listRefs} against {@code git http-backend}, which the loopback server {@link TestHttps} runs. */
public class ListRefsTest {
    private static final String REPO = "example.com/o/r";
    private static final URI URL = URI.create("https://" + REPO + ".git");
    private static final URI GITHUB_URL = URI.create("https://github.com/o/r.git");
    private static final List<String> TAGS = Collections.singletonList("refs/tags/");

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private final List<String> userAgents = new CopyOnWriteArrayList<>();
    private TestHttps server;

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    private Lip lip(String appName, Config config) throws LipException {
        OkHttpClient transport = server.client.newBuilder().addInterceptor(chain -> {
            userAgents.add(chain.request().header("User-Agent"));
            return chain.proceed(chain.request());
        }).build();
        return new Lip(new Host(new Environment(appName, "other/1.0", tmp.getRoot(), transport),
                new Profile("server", "win-x64"), config, null, null, null, null, null, null));
    }

    private void failsWith(String code, URI url, Cancel cancel) throws LipException {
        Lip lip = lip("LeviLauncher", null);
        try {
            lip.listRefs(url, TAGS, cancel);
            fail(code);
        } catch (LipException e) {
            assertEquals(code, e.code());
        }
        assertTrue(server.requests.isEmpty());
    }

    @Test
    public void listsTheRefsWithAnnotatedTagsPeeled() throws Exception {
        String c1 = server.commit(REPO, "+v1.0.0", "lip.toml", "x");
        String c2 = server.commit(REPO, "v1.1.0", "lip.toml", "y");
        Lip lip = lip("LeviLauncher", null);

        Map<String, String> refs = new TreeMap<>();
        refs.put("refs/tags/v1.0.0", c1);
        refs.put("refs/tags/v1.1.0", c2);
        assertEquals(refs, lip.listRefs(URL, TAGS, null));
        assertEquals(Collections.singletonMap("refs/tags/v1.0.0", c1),
                lip.listRefs(URL, Collections.singletonList("refs/tags/v1.0.0"), null));
        assertEquals(Collections.emptyMap(), lip.listRefs(URL, Collections.<String>emptyList(), null));
        refs.put("refs/heads/main", c2);
        assertEquals(refs, lip.listRefs(URL, Arrays.asList("refs/heads/", "refs/tags/"), null));
        assertTrue(server.requests.toString(), server.requests.stream().allMatch(r -> r.contains("example.com/o/r.git/")));
    }

    // lip-sdk(3), "Host": the User-Agent of git requests names the host, "lip" without a name.
    @Test
    public void namesTheHostInTheUserAgent() throws Exception {
        server.commit(REPO, "v1.0.0", "lip.toml", "x");
        for (String appName : new String[] {"LeviLauncher", "", null}) {
            userAgents.clear();
            lip(appName, null).listRefs(URL, TAGS, null);
            assertTrue(userAgents.size() > 0);
            String name = appName == null || appName.isEmpty() ? "lip" : appName;
            for (String userAgent : userAgents) assertEquals("git/2.0 (" + name + ")", userAgent);
        }
    }

    // REQ-CFG-005: the proxy of Host.config comes first, and GitHub when it does not answer.
    @Test
    public void triesTheGithubProxyFirstThenGithub() throws Exception {
        String c = server.commit("github.com/o/r", "v1.0.0", "f", "1");
        assertEquals(Collections.singletonMap("refs/tags/v1.0.0", c),
                lip("", new Config("https://proxy.test/gh", false)).listRefs(GITHUB_URL, TAGS, null));
        assertEquals("GET proxy.test/gh/https://github.com/o/r.git/info/refs", server.requests.get(0));
        assertEquals("GET github.com/o/r.git/info/refs", server.requests.get(1));
    }

    // REQ-CFG-005: without a proxy or a configuration, GitHub is reached directly.
    @Test
    public void reachesGithubDirectlyWithoutAProxy() throws Exception {
        String c = server.commit("github.com/o/r", "v1.0.0", "f", "1");
        for (Config config : new Config[] {null, new Config("", false), new Config(null, true)}) {
            assertEquals(Collections.singletonMap("refs/tags/v1.0.0", c), lip("", config).listRefs(GITHUB_URL, TAGS, null));
        }
        for (String r : server.requests) assertTrue(r, r.contains(" github.com/o/r.git/"));
    }

    @Test
    public void refusesHttpAndACancelledCallWithoutARequest() throws Exception {
        failsWith("ERR_PKG_OPERATION_FAILED", URI.create("http://example.com/o/r.git"), null);
        Cancel cancel = new Cancel();
        cancel.cancel();
        failsWith("ERR_PKG_TASK_CANCELLED", URL, cancel);
    }
}
