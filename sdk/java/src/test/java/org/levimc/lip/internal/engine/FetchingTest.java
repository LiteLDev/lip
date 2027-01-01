package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import okhttp3.Interceptor;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.ConcurrentWorkspace;
import org.levimc.lip.Confirmer;
import org.levimc.lip.GameVersion;
import org.levimc.lip.HookConfirmation;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.PreparedWorkspace;
import org.levimc.lip.Progress;
import org.levimc.lip.ProvidedPackage;
import org.levimc.lip.ProvidedVersion;
import org.levimc.lip.Reporter;
import org.levimc.lip.SourceProvider;
import org.levimc.lip.SourceQuery;
import org.levimc.lip.StreamArchiveReader;
import org.levimc.lip.internal.HostInternals;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.net.ConnectException;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.zip.CRC32;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** Parallel fetching, retries, shared objects, file-backed archives and batched writes. */
public class FetchingTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static final OperationOptions RUN = new OperationOptions(false, false, false);
    private final long threshold = Http.segmentThreshold, backoff = Http.retryBackoff, inMemory = Bytes.inMemory,
            budget = Storage.budget;
    private File ws, cache;
    private TestHttps server;
    private final List<String> seen = new CopyOnWriteArrayList<>();

    @Before
    public void setUp() throws Exception {
        ws = tmp.newFolder("ws");
        cache = new File(tmp.getRoot(), "cache");
        Http.retryBackoff = 1;
    }

    @After
    public void tearDown() throws Exception {
        Http.segmentThreshold = threshold;
        Http.retryBackoff = backoff;
        Bytes.inMemory = inMemory;
        Storage.budget = budget;
        if (server != null) server.close();
    }

    private OkHttpClient client(Interceptor i) {
        return new OkHttpClient.Builder().addInterceptor(chain -> {
            seen.add(chain.request().url().toString());
            return i.intercept(chain);
        }).build();
    }

    private static Response.Builder respond(Interceptor.Chain c, int code, byte[] body) {
        return new Response.Builder().request(c.request()).protocol(Protocol.HTTP_1_1).code(code).message("x")
                .body(ResponseBody.create(body, null));
    }

    private Http http(OkHttpClient c, String proxy) {
        return new Http(c, cache, proxy, new Cancel(), HostInternals.NOOP_REPORTER);
    }

    private Engine engine(OkHttpClient c) {
        return new Engine(ws, new Cache(cache), c, "android-arm64", null);
    }

    private static byte[] random(int n) {
        byte[] b = new byte[n];
        new Random(7).nextBytes(b);
        return b;
    }

    private static byte[] utf8(String s) {
        return s.getBytes(StandardCharsets.UTF_8);
    }

    private static byte[] stored(Map<String, byte[]> files) throws IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream();
        try (ZipOutputStream z = new ZipOutputStream(b)) {
            for (Map.Entry<String, byte[]> e : files.entrySet()) {
                ZipEntry x = new ZipEntry(e.getKey());
                x.setMethod(ZipEntry.STORED);
                x.setSize(e.getValue().length);
                CRC32 crc = new CRC32();
                crc.update(e.getValue());
                x.setCrc(crc.getValue());
                z.putNextEntry(x);
                z.write(e.getValue());
            }
        }
        return b.toByteArray();
    }

    private static String place(String src, String dest) {
        return "assets = [{ type = \"self\", place = [{ src = \"" + src + "\", dest = \"" + dest + "\" }] }]\n";
    }

    private List<String> cached() {
        String[] l = cache.list();
        return l == null ? Collections.<String>emptyList() : Arrays.asList(l);
    }

    @Test
    public void retriesWhenBusy() throws Exception {
        AtomicInteger n = new AtomicInteger();
        OkHttpClient c = client(ch -> {
            int i = n.incrementAndGet();
            if (i == 1) return respond(ch, 429, new byte[0]).header("Retry-After", "0").build();
            if (i == 2) return respond(ch, 503, new byte[0]).build();
            return respond(ch, 200, TestHttps.zip("a", "b")).build();
        });
        http(c, null).zip("https://example.com/a.zip", false, "p").close();
        assertEquals(3, n.get());

        n.set(0);
        try {
            http(client(ch -> { n.incrementAndGet(); return respond(ch, 503, new byte[0]).build(); }), null)
                    .zip("https://example.com/b.zip", false, "p");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NETWORK, e.kind);
        }
        assertEquals(3, n.get());

        n.set(0);
        try {
            http(client(ch -> { n.incrementAndGet(); return respond(ch, 429, new byte[0]).header("Retry-After", "3600").build(); }), null)
                    .getOrNull("https://example.com/c");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NETWORK, e.kind);
        }
        assertEquals(1, n.get());
    }

    @Test
    public void skipsAnUnreachableProxyForTheOperation() throws Exception {
        OkHttpClient c = client(ch -> {
            if (ch.request().url().host().equals("proxy.test")) throw new ConnectException("refused");
            if (ch.request().url().encodedPath().equals("/missing")) return respond(ch, 404, new byte[0]).build();
            return respond(ch, 200, TestHttps.zip("a", "b")).build();
        });
        Http h = http(c, "https://proxy.test");
        h.zip("https://github.com/a.zip", false, "p").close();
        h.zip("https://raw.githubusercontent.com/b.zip", false, "p").close();
        try {
            h.zip("https://github.com/missing", false, "p");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NETWORK, e.kind);
        }
        assertEquals(1, seen.stream().filter(u -> u.contains("proxy.test")).count());
        http(c, "https://proxy.test").zip("https://github.com/c.zip", false, "p").close();
        assertEquals(2, seen.stream().filter(u -> u.contains("proxy.test")).count());
    }

    @Test
    public void noDiscoveryAfterAGitTimeout() throws Exception {
        try {
            new Git(http(client(ch -> { throw new SocketTimeoutException("timeout"); }), null)).lsRefs("example.com/o/r");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NETWORK, e.kind);
        }
        assertEquals(Collections.singletonList("https://example.com/o/r.git/git-upload-pack"), seen);
    }

    private OkHttpClient ranges(byte[] body, boolean honour, List<String> asked) {
        return client(ch -> {
            String range = ch.request().header("Range");
            if (range == null) return respond(ch, 200, body).header("Accept-Ranges", "bytes").header("ETag", "\"v\"").build();
            asked.add(range);
            assertEquals("\"v\"", ch.request().header("If-Range"));
            if (!honour) return respond(ch, 200, body).build();
            String[] f = range.substring(6).split("-");
            int from = Integer.parseInt(f[0]), to = Integer.parseInt(f[1]);
            return respond(ch, 206, Arrays.copyOfRange(body, from, to + 1))
                    .header("Content-Range", "bytes " + from + "-" + to + "/" + body.length).build();
        });
    }

    @Test
    public void downloadsLargeFilesInSegments() throws Exception {
        Http.segmentThreshold = 100000;
        byte[] data = random(600000), zip = PreparedWorkspace.zip(Collections.singletonMap("big", data));
        List<String> asked = new CopyOnWriteArrayList<>();
        try (Archive a = http(ranges(zip, true, asked), null).zip("https://example.com/a.zip", false, "p")) {
            assertArrayEquals(data, a.read("big"));
        }
        assertEquals(3, asked.size());
        assertEquals(4, seen.size());
        assertArrayEquals(zip, Files.readAllBytes(new File(cache, Http.entryName("https://example.com/a.zip")).toPath()));

        seen.clear();
        try (Archive a = http(ranges(zip, false, asked), null).zip("https://example.com/b.zip", false, "p")) {
            assertArrayEquals(data, a.read("big"));
        }
        assertArrayEquals(zip, Files.readAllBytes(new File(cache, Http.entryName("https://example.com/b.zip")).toPath()));
        assertEquals(2, cached().size());
    }

    @Test
    public void sharesOneDownload() throws Exception {
        // REQ-WKS-008
        CountDownLatch in = new CountDownLatch(1), go = new CountDownLatch(1);
        OkHttpClient c = client(ch -> {
            in.countDown();
            ConcurrentWorkspace.hold(go, ch);
            return respond(ch, 200, TestHttps.zip("a", "b")).build();
        });
        Cancel first = new Cancel();
        FutureTask<String> one = ConcurrentWorkspace.start(() -> {
            try {
                new Http(c, cache, null, first, HostInternals.NOOP_REPORTER).zip("https://example.com/a.zip", false, "p").close();
                return "ok";
            } catch (PackageException e) {
                return e.kind.name();
            }
        });
        assertTrue(ConcurrentWorkspace.await(in));
        FutureTask<List<String>> two = ConcurrentWorkspace.start(() -> {
            try (Archive a = http(c, null).zip("https://example.com/a.zip", false, "p")) {
                return a.files();
            }
        });
        Thread.sleep(200);
        first.cancel();
        assertEquals("CANCELLED", ConcurrentWorkspace.await(one));
        go.countDown();
        assertEquals(Collections.singletonList("a"), ConcurrentWorkspace.await(two));
        assertEquals(1, seen.size());
    }

    private static final class Bars implements Reporter {
        final Map<String, Boolean> done = Collections.synchronizedMap(new LinkedHashMap<>());
        @Override public void info(String m) { }
        @Override public void success(String m) { }
        @Override public void warning(String m) { }
        @Override public void error(String m) { }
        @Override public void progress(Progress p) { done.put(p.id(), p.done()); }
    }

    private static final Confirmer YES = new Confirmer() {
        @Override public boolean confirmHooks(List<HookConfirmation> p, Cancel c) { return true; }
        @Override public boolean confirmGame(GameVersion a, GameVersion b, Cancel c) { return true; }
    };

    private File manyFiles(String hook) throws IOException {
        Map<String, byte[]> files = new LinkedHashMap<>();
        files.put("lip.toml", utf8(TestHttps.toml("example.com/many", "1.0.0", place("d/", "out/")
                + (hook == null ? "" : "hooks = { post_install = [\"" + hook + "\"] }"))));
        for (int i = 0; i < 300; i++) files.put("d/" + (i % 5) + "/f" + i, utf8("v" + i));
        File z = new File(tmp.getRoot(), "many.zip");
        Files.write(z.toPath(), PreparedWorkspace.zip(files));
        return z;
    }

    @Test
    public void batchedWritesFinishBeforeHooks() throws Exception {
        Bytes.inMemory = 100;
        File z = manyFiles("check");
        PreparedWorkspace.write(new File(ws, "out/0/f0"), utf8("old"));
        AtomicInteger found = new AtomicInteger();
        Engine e = engine(client(ch -> { throw new IOException("offline"); })).confirmer(YES)
                .commandRunner((dir, cmd, env, out, c) -> {
                    for (int i = 0; i < 300; i++) if (new File(dir, "out/" + (i % 5) + "/f" + i).isFile()) found.incrementAndGet();
                    return 0;
                });
        e.install(Collections.singletonList(z.getPath()), RUN, new Cancel());
        assertEquals(300, found.get());
        assertArrayEquals(utf8("v0"), Files.readAllBytes(new File(ws, "out/0/f0").toPath()));
        assertEquals(300, e.packages(new Cancel()).get(0).files().size());
        assertEquals(Collections.emptyList(), cached());
    }

    @Test
    public void batchedWritesRollBack() throws Exception {
        File z = manyFiles("fail");
        PreparedWorkspace.write(new File(ws, "out/0/f0"), utf8("old"));
        Bars bars = new Bars();
        Engine e = engine(client(ch -> { throw new IOException("offline"); })).confirmer(YES).reporter(bars)
                .commandRunner((dir, cmd, env, out, c) -> 1);
        try {
            e.install(Collections.singletonList(z.getPath()), RUN, new Cancel());
            fail();
        } catch (PackageException ex) {
            assertEquals(PackageException.Kind.HOOK_FAILED, ex.kind);
        }
        assertArrayEquals(utf8("old"), Files.readAllBytes(new File(ws, "out/0/f0").toPath()));
        assertArrayEquals(new String[] {"0"}, new File(ws, "out").list());
        assertArrayEquals(new String[] {"f0"}, new File(ws, "out/0").list());
        assertFalse(bars.done.toString(), bars.done.containsValue(false));
    }

    @Test
    public void progressEndsWhenADownloadFails() throws Exception {
        Bars bars = new Bars();
        OkHttpClient c = client(ch -> new Response.Builder().request(ch.request()).protocol(Protocol.HTTP_1_1).code(200)
                .message("x").body(ResponseBody.create(okio.Okio.buffer(okio.Okio.source(new ByteArrayInputStream(new byte[10]))), null, 100)).build());
        try {
            new Http(c, cache, null, new Cancel(), bars).zip("https://example.com/a.zip", false, "p");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NETWORK, e.kind);
        }
        assertEquals(Boolean.TRUE, bars.done.get("download:https://example.com/a.zip"));
    }

    @Test
    public void aDamagedEntryFailsBeforeAnythingChanges() throws Exception {
        Map<String, byte[]> files = new LinkedHashMap<>();
        files.put("lip.toml", utf8(TestHttps.toml("example.com/bad", "1.0.0", place("d/", "out/"))));
        files.put("d/a", utf8("aaaaaaaa"));
        files.put("d/b", utf8("MARKER-CONTENT"));
        byte[] zip = stored(files);
        int at = new String(zip, StandardCharsets.ISO_8859_1).indexOf("MARKER");
        zip[at] = 'X';
        File z = new File(tmp.getRoot(), "bad.zip");
        Files.write(z.toPath(), zip);
        try {
            engine(client(ch -> { throw new IOException("offline"); })).install(Collections.singletonList(z.getPath()),
                    new OperationOptions(true, false, false), new Cancel());
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.IO, e.kind);
        }
        assertFalse(new File(ws, "out").exists());
    }

    @Test
    public void snapshotsAndWindows() throws Exception {
        Bytes.inMemory = 100;
        byte[] inner = PreparedWorkspace.zip(Collections.singletonMap("x", random(500)));
        File outer = new File(tmp.getRoot(), "outer.zip");
        Files.write(outer.toPath(), stored(Collections.singletonMap("inner.zip", inner)));
        try (Archive a = Archive.snapshot(outer, cache)) {
            assertEquals(1, cached().size());
            assertTrue(cached().get(0).endsWith(".tmp"));
            Files.write(outer.toPath(), new byte[10]);
            try (Archive n = Archive.nested(a, "inner.zip", "inner", cache)) {
                assertEquals(1, cached().size());
                assertArrayEquals(random(500), n.read("x"));
            }
        }
        assertEquals(Collections.emptyList(), cached());
        try (Archive a = Archive.inMemory(Collections.singletonMap("y", TestHttps.zip("q", "r")))) {
            assertNull(Archive.directory(ws).window("y"));
            try (Archive n = Archive.nested(a, "y", "y", cache)) {
                assertArrayEquals(utf8("r"), n.read("q"));
            }
        }
    }

    @Test
    public void storesLargeLocalContentByStreaming() throws Exception {
        Storage.budget = 1000;
        byte[] data = random(200000);
        byte[] toml = utf8(TestHttps.toml("levimc.internal/custom/Big", "1.0.0", place("data.bin", "custom/data.bin")));
        File src = tmp.newFile("big.custom");
        SourceProvider sp = new SourceProvider() {
            @Override public boolean handlesLocation(String l) { return false; }
            @Override public List<ProvidedVersion> listVersions(SourceQuery q, Cancel c) { return Collections.emptyList(); }
            @Override public ProvidedPackage readPackage(SourceQuery q, String v, Cancel c) { return null; }
            @Override public ProvidedPackage readLocal(File p, String side, String platform, Cancel c) {
                return new ProvidedPackage(toml, new StreamArchiveReader() {
                    @Override public List<String> files() { return Collections.singletonList("data.bin"); }
                    @Override public byte[] open(String f, Cancel k) { throw new AssertionError("open"); }
                    @Override public InputStream openStream(String f, Cancel k) { return new ByteArrayInputStream(data); }
                    @Override public void close() { }
                }, true, "custom", "Big");
            }
        };
        Engine e = engine(client(ch -> { throw new IOException("offline"); })).sourceProvider(sp);
        LocalContent lp = e.readLocal(src, new Cancel());
        File kept = e.store(lp, new Cancel());
        e.install(Collections.singletonList(src.getPath()), RUN, new Cancel());
        assertTrue(kept.isFile());
        assertArrayEquals(data, Files.readAllBytes(new File(ws, "custom/data.bin").toPath()));
    }

    private void git() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
    }

    private String publish(String repo, String entry) throws Exception {
        String c = server.commit(repo, "v1.0.0", "lip.toml", TestHttps.toml(repo, "1.0.0", entry), "a", "A" + repo, "b", "B" + repo);
        TestHttps.git(new File(server.gitRoot, repo + ".git"), "config", "uploadpack.allowFilter", "true");
        return c;
    }

    @Test
    public void gitObjectsAreSharedAndBlobsBatched() throws Exception {
        git();
        Storage.budget = 10;
        String repo = "example.com/o/r";
        publish(repo, place("", "out/"));
        engine(server.client).install(Collections.singletonList(repo), RUN, new Cancel());
        assertArrayEquals(utf8("B" + repo), Files.readAllBytes(new File(ws, "out/b").toPath()));
        // ls-refs, the commit, lip.toml, and both files at once.
        assertEquals(server.requests.toString(), 4, server.requests.size());
        assertEquals(Collections.emptyList(), cached());

        server.requests.clear();
        Engine other = new Engine(tmp.newFolder("ws2"), new Cache(cache), server.client, "android-arm64", null);
        other.plan(Collections.singletonList(repo), false, new Cancel());
        assertEquals(1, server.requests.size());
        other.install(Collections.singletonList(repo), RUN, new Cancel());
        assertEquals("the plan's tags are reused", 1, server.requests.size());

        server.requests.clear();
        ObjectStore.clear();
        other.update(Collections.singletonList(repo), RUN, new Cancel());
        assertEquals("an unchanged commit is not read again", 1, server.requests.size());
    }

    @Test
    public void resolvesRequestsAndDependenciesInParallel() throws Exception {
        // REQ-WKS-009
        git();
        String deps = "deps = { \"example.com/o/c\" = \"*\", \"example.com/o/d\" = \"*\" }\n";
        publish("example.com/o/a", deps);
        for (String n : new String[] {"b", "c", "d"}) publish("example.com/o/" + n, "");
        CountDownLatch roots = new CountDownLatch(2), leaves = new CountDownLatch(2);
        List<String> late = new CopyOnWriteArrayList<>();
        List<String> met = Collections.synchronizedList(new ArrayList<>());
        OkHttpClient c = server.client.newBuilder().addInterceptor(ch -> {
            String path = ch.request().url().encodedPath();
            String n = path.substring(3, 4);
            boolean first;
            synchronized (met) {
                first = !met.contains(n);
                met.add(n);
            }
            if (first) {
                CountDownLatch l = n.equals("a") || n.equals("b") ? roots : leaves;
                l.countDown();
                try {
                    if (!ConcurrentWorkspace.await(l)) late.add(n);
                } catch (InterruptedException e) {
                    throw new IOException(e);
                }
            }
            return ch.proceed(ch.request());
        }).build();
        engine(c).install(Arrays.asList("example.com/o/a", "example.com/o/b"), RUN, new Cancel());
        assertEquals(Collections.emptyList(), late);
    }
}
