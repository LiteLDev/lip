package org.levimc.lip.sources;

import org.levimc.lip.Cancel;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.TestHttps;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;

import java.io.File;
import java.io.IOException;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * The public git remote client of org.levimc.lip.sources against {@code git http-backend} (it lives here for the
 * loopback server of the engine tests, {@link TestHttps}).
 */
public class GitRemoteClientTest {
    private static final String REPO = "example.com/o/r";
    private static final String URL = "https://" + REPO + ".git";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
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

    private GitRemoteClient client(String proxy) {
        return new GitRemoteClient(server.client, proxy, new ObjectCache());
    }

    private long posts() {
        return server.requests.stream().filter(r -> r.startsWith("POST")).count();
    }

    private Map<String, String> blobs(GitRemoteClient c, List<String> ids) throws IOException {
        Map<String, String> out = new LinkedHashMap<>();
        c.fetchBlobs(URL, ids, (id, in) -> {
            java.io.ByteArrayOutputStream baos = new java.io.ByteArrayOutputStream();
            byte[] buf = new byte[4096];
            for (int n; (n = in.read(buf)) > 0; ) baos.write(buf, 0, n);
            out.put(id, new String(baos.toByteArray(), StandardCharsets.UTF_8));
        }, null);
        return out;
    }

    @Test
    public void listsRefsTreesAndBlobs() throws Exception {
        String c1 = server.commit(REPO, "+v1.0.0", "lip.toml", "x", "src/a.txt", "A");
        File work = new File(tmp.getRoot(), "server/work/" + REPO);
        Files.createSymbolicLink(new File(work, "link").toPath(), new File("src/a.txt").toPath());
        String c2 = server.commit(REPO, "v1.1.0", "src/b.txt", "B");
        TestHttps.git(new File(server.gitRoot, REPO + ".git"), "config", "uploadpack.allowFilter", "true");
        GitRemoteClient c = client(null);

        List<String> refs = new ArrayList<>();
        for (GitRemoteClient.Ref r : c.listRefs(URL, Collections.singletonList("refs/tags/"), null)) {
            refs.add(r.name() + " " + (r.peeledObjectId() != null ? "peeled " + r.peeledObjectId() : r.objectId()));
        }
        refs.sort(null);
        assertEquals(Arrays.asList("refs/tags/v1.0.0 peeled " + c1, "refs/tags/v1.1.0 " + c2), refs);

        List<GitRemoteClient.TreeEntry> tree = c.listTree(URL, c2, null);
        List<String> paths = new ArrayList<>();
        for (GitRemoteClient.TreeEntry e : tree) paths.add(e.path() + " " + e.mode() + " " + e.isRegularFile());
        assertEquals(Arrays.asList("link 120000 false", "lip.toml 100644 true", "src/a.txt 100644 true",
                "src/b.txt 100644 true"), paths);
        long before = posts();
        assertEquals(tree.size(), c.listTree(URL, c2, null).size());
        assertEquals("the file list is kept", before, posts());

        // A tag object names its commit.
        String tag = c.listRefs(URL, Collections.singletonList("refs/tags/v1.0.0"), null).get(0).objectId();
        assertEquals(2, c.listTree(URL, tag, null).size());

        List<String> ids = Arrays.asList(tree.get(2).objectId(), tree.get(3).objectId());
        before = posts();
        Map<String, String> got = blobs(c, ids);
        assertEquals(Arrays.asList("A", "B"), new ArrayList<>(got.values()));
        assertEquals(before + 1, posts());
        assertEquals(got, blobs(c, ids));
        assertEquals("the blobs are kept", before + 1, posts());
        assertTrue(server.requests.toString(), server.requests.stream().allMatch(r -> r.contains("example.com/o/r.git/")));
    }

    @Test
    public void refusesARemoteWithoutPartialFetches() throws Exception {
        String c = server.commit(REPO, null, "a", "1");
        try {
            client(null).listTree(URL, c, null);
            fail();
        } catch (IOException e) {
            assertTrue(e.getMessage(), e.getMessage().contains("shallow and partial"));
        }
        assertEquals(0, posts());
    }

    @Test
    public void triesTheGithubProxyFirstThenGithub() throws Exception {
        String c = server.commit("github.com/o/r", "v1.0.0", "f", "1");
        GitRemoteClient.Ref r = client("https://proxy.test/gh").listRefs("https://github.com/o/r.git",
                Collections.singletonList("refs/tags/"), null).get(0);
        assertEquals(c, r.objectId());
        assertNull(r.peeledObjectId());
        assertTrue(server.requests.toString(), server.requests.get(0).startsWith("GET proxy.test/gh/https://github.com/o/r.git/info/refs"));
        assertTrue(server.requests.get(1).startsWith("GET github.com/o/r.git/info/refs"));
    }

    @Test
    public void hasTheUserAgentOfLipAndRefusesHttp() throws Exception {
        assertEquals("git/2.0 (lip)", GitRemoteClient.DEFAULT_USER_AGENT);
        try {
            client(null).listRefs("http://example.com/o/r.git", Collections.singletonList("refs/tags/"), null);
            fail();
        } catch (IOException expected) {
            // not https
        }
        assertTrue(server.requests.isEmpty());
    }

    @Test
    public void aGitRemoteGivesRefsPathsAndContents() throws Exception {
        String c1 = server.commit(REPO, "+v1.0.0", "lip.toml", "x", "src/a.txt", "A");
        TestHttps.git(new File(server.gitRoot, REPO + ".git"), "config", "uploadpack.allowFilter", "true");
        Host host = new Host(null, null, null, null,
                new TestEnvironment("UTC", Collections.<String>emptyList()).transport(server.client));
        GitRemote remote = new GitRemote(URI.create(URL), host, null, new ObjectCache());
        assertEquals(URI.create(URL), remote.url());
        assertEquals(Collections.singletonMap("refs/tags/v1.0.0", c1),
                remote.listRefs(Collections.singletonList("refs/tags/"), null));
        assertEquals(Arrays.asList("lip.toml", "src/a.txt"), remote.listTree(c1, null));
        Map<String, byte[]> blobs = remote.fetchBlobs(c1, Arrays.asList("src/a.txt", "lip.toml"), null);
        assertEquals(Arrays.asList("src/a.txt", "lip.toml"), new ArrayList<>(blobs.keySet()));
        assertEquals("A", new String(blobs.get("src/a.txt"), StandardCharsets.UTF_8));
        try {
            remote.fetchBlobs(c1, Collections.singletonList("none"), null);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_INVALID_ARGUMENT", e.code());
        }
        org.levimc.lip.Cancel cancel = new org.levimc.lip.Cancel();
        cancel.cancel();
        try {
            remote.listTree(c1, cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
    }
}
