package org.levimc.lip.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.engine.ConcurrentWorkspace.await;
import static org.levimc.lip.engine.ConcurrentWorkspace.call;
import static org.levimc.lip.engine.ConcurrentWorkspace.start;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.ArchiveReader;
import org.levimc.lip.host.AssetPlanResult;
import org.levimc.lip.host.PlannedWrite;
import org.levimc.lip.host.StreamArchiveReader;
import org.levimc.lip.sources.ArchiveSource;
import org.levimc.lip.sources.Sources;

import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.channels.FileLock;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;
import java.util.concurrent.atomic.AtomicInteger;

/** Concurrent operations (lip-sdk(3), "Concurrent operations") and streamed archives (lip-sdk(3), "host"). */
public class ConcurrencyTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private ConcurrentWorkspace w;
    private final CountDownLatch held = new CountDownLatch(1), release = new CountDownLatch(1);
    private FutureTask<String> holder;

    @Before
    public void setUp() throws Exception {
        w = new ConcurrentWorkspace(tmp.getRoot());
    }

    @After
    public void tearDown() {
        release.countDown();
    }

    private static String p(String name) {
        return "{name:'" + name + "',version:'1.0.0'}";
    }

    /** Holds the workspace lock with another operation of this process, stopped in its hook command. */
    private void holdLock() throws Exception {
        w.offer("{name:'holder',version:'1.0.0',hook:'hold'}");
        w.onHook = () -> {
            held.countDown();
            try {
                release.await();
            } catch (InterruptedException e) {
                throw new IllegalStateException(e);
            }
        };
        Engine e = w.open(true);
        holder = start(() -> call(e, "install", "holder"));
        assertTrue(await(held));
        w.onHook = () -> { };
    }

    private void releaseLock() throws Exception {
        release.countDown();
        assertEquals("ok", await(holder));
    }

    private static void assertWaiting(FutureTask<?> f) throws Exception {
        Thread.sleep(200);
        assertFalse("the call did not wait: " + (f.isDone() ? f.get() : ""), f.isDone());
    }

    private CountDownLatch watch(String asset) {
        CountDownLatch seen = new CountDownLatch(1);
        w.gate = (a, chain) -> {
            if (a.equals(asset)) seen.countDown();
        };
        return seen;
    }

    private Map<String, String> snapshot() throws IOException {
        Map<String, String> out = new TreeMap<>();
        for (File f : w.ws.listFiles()) {
            if (!f.getName().equals(".lip")) {
                out.putAll(w.files(f));
                continue;
            }
            for (File g : f.listFiles()) {
                if (g.getName().equals("lock")) out.put(".lip/lock", "");
                else out.putAll(w.files(g));
            }
        }
        return out;
    }

    @Test
    public void preparationIsSkippedWhileAJournalIsLeft() throws Exception {
        // REQ-WKS-006
        w.offer(p("a"));
        PreparedWorkspace.write(new File(w.ws, ".lip/journal"),
                "{\"op\":\"Begin\",\"path\":\"\",\"to\":\"2026-01-01T00:00:00Z\"}\n{\"op\":\"CreateFile\",\"path\":\"left\"}\n"
                        .getBytes(StandardCharsets.UTF_8));
        PreparedWorkspace.write(new File(w.ws, "left"), new byte[] {1});
        List<String> seen = new CopyOnWriteArrayList<>();
        Engine other = w.open(false);
        w.gate = (a, chain) -> seen.add(w.journal() + " " + new File(w.ws, "left").exists() + " " + call(other, "recover"));
        assertEquals("ok", call(w.open(true), "install", "a"));
        assertEquals(Collections.singletonList("false false " + ErrorCodes.ERR_PKG_WORKSPACE_LOCKED), seen);
    }

    @Test
    public void preparationTouchesNeitherWorkspaceNorHost() throws Exception {
        // REQ-WKS-006
        w.agreeToGame = true;
        w.offer("{name:'a',version:'1.0.0',hook:'echo',ranges:{minecraft:'1.26.70'}}");
        w.offer("{name:'b',version:'1.0.0',type:'mcpack'}");
        holdLock();
        Map<String, String> before = snapshot();
        w.hostCalls.clear();
        CountDownLatch both = new CountDownLatch(2);
        w.gate = (a, chain) -> both.countDown();
        Engine e = w.open(true);
        FutureTask<String> f = start(() -> call(e, "install", "a", "b"));
        assertTrue("no download while preparing", await(both));
        assertWaiting(f);
        assertEquals(Collections.emptyList(), w.hostCalls);
        assertEquals(before, snapshot());
        releaseLock();
        assertEquals("ok", await(f));
        assertTrue(w.hostCalls.toString(), w.hostCalls.containsAll(Arrays.asList("confirmGame", "confirmHooks", "planInstall", "installGame")));
        assertEquals(2, w.downloads.stream().filter(d -> !d.equals("holder")).count());
    }

    @Test
    public void setupPreparationTouchesNeitherWorkspaceNorHost() throws Exception {
        // REQ-WKS-006
        w.agreeToGame = true;
        w.offer("{name:'a',version:'1.0.0',type:'mcpack',hook:'echo'}");
        holdLock();
        Map<String, String> before = snapshot();
        w.hostCalls.clear();
        CountDownLatch seen = watch("a");
        Engine e = w.open(true);
        FutureTask<String> f = start(() -> {
            e.setup(new SetupRequest("1.26.70.3", "windows", false, null, ConcurrentWorkspace.ids(Collections.singletonList("a"))),
                    ConcurrentWorkspace.RUN, new Cancel());
            return "ok";
        });
        assertTrue("no download while preparing", await(seen));
        assertWaiting(f);
        assertEquals(Collections.emptyList(), w.hostCalls);
        assertEquals(before, snapshot());
        releaseLock();
        assertEquals("ok", await(f));
        assertTrue(w.hostCalls.toString(), w.hostCalls.contains("installGame"));
    }

    @Test
    public void everyLockingCallWaits() throws Exception {
        // REQ-WKS-007
        w.offer(p("a"));
        w.offer(p("b"));
        w.offer(p("c"));
        w.offer(p("d"));
        assertEquals("ok", call(w.open(false), "install", "b", "c"));
        w.offer("{name:'b',version:'1.1.0',asset:'b2'}");
        holdLock();
        Engine e = w.open(true);
        List<FutureTask<String>> waiting = new ArrayList<>();
        waiting.add(start(() -> call(e, "install", "a")));
        waiting.add(start(() -> call(e, "update", "b")));
        waiting.add(start(() -> call(e, "uninstall", "c")));
        waiting.add(start(() -> call(e, "setup", "d")));
        waiting.add(start(() -> call(e, "adopt")));
        waiting.add(start(() -> call(e, "recover")));
        waiting.add(start(() -> call(e, "releaseLocalOwner")));
        Thread.sleep(300);
        for (FutureTask<String> f : waiting) assertFalse("a call did not wait", f.isDone());
        releaseLock();
        for (FutureTask<String> f : waiting) assertEquals("ok", await(f));
        assertEquals(Arrays.asList("a@1.0.0", "b@1.1.0", "d@1.0.0", "holder@1.0.0"), w.installed());
    }

    @Test
    public void waitingCallsRunInArrivalOrder() throws Exception {
        // REQ-WKS-007
        List<String> order = new CopyOnWriteArrayList<>();
        for (int i = 0; i < 4; i++) w.offer("{name:'q" + i + "',version:'1.0.0',hook:'h'}");
        holdLock();
        w.onHook = () -> {
            for (int i = 0; i < 4; i++) {
                if (new File(w.ws, "pkgs/q" + i + "/data").exists() && !order.contains("q" + i)) order.add("q" + i);
            }
        };
        Engine e = w.open(true);
        List<String> want = Arrays.asList("q2", "q0", "q3", "q1");
        List<FutureTask<String>> waiting = new ArrayList<>();
        for (String q : want) {
            CountDownLatch seen = watch(q);
            waiting.add(start(() -> call(e, "install", q)));
            assertTrue(await(seen));
            Thread.sleep(150);
        }
        releaseLock();
        for (FutureTask<String> f : waiting) assertEquals("ok", await(f));
        assertEquals(want, order);
    }

    @Test
    public void waitsForALockOfAnotherProcess() throws Exception {
        // REQ-WKS-007
        w.offer(p("a"));
        FutureTask<String> f;
        try (RandomAccessFile lock = new RandomAccessFile(new File(w.ws, ".lip/lock"), "rw");
             FileLock l = lock.getChannel().lock()) {
            Engine e = w.open(true);
            f = start(() -> call(e, "install", "a"));
            assertWaiting(f);
        }
        assertEquals("ok", await(f));
    }

    @Test
    public void cancellingAWaitingCall() throws Exception {
        // REQ-WKS-007, REQ-WKS-008
        w.offer(p("a"));
        holdLock();
        Map<String, String> before = snapshot();
        Engine e = w.open(true);
        for (String op : Arrays.asList("install", "uninstall", "setup", "adopt", "recover", "releaseLocalOwner")) {
            Cancel cancel = new Cancel();
            FutureTask<String> f = start(() -> call(e, op, Collections.singletonList("a"), cancel));
            assertWaiting(f);
            cancel.cancel();
            assertEquals(op, ErrorCodes.ERR_PKG_TASK_CANCELLED, await(f));
        }
        assertEquals(before, snapshot());
        releaseLock();
        assertEquals("ok", call(e, "install", "a"));
    }

    @Test
    public void defaultModeFailsAtOnce() throws Exception {
        // REQ-WKS-007
        w.offer(p("a"));
        assertFalse(new EngineOptions("server", "win-x64", null, false, null).concurrent());
        holdLock();
        Engine e = w.open(false);
        for (String op : Arrays.asList("install", "uninstall", "setup", "adopt", "recover", "releaseLocalOwner")) {
            assertEquals(op, ErrorCodes.ERR_PKG_WORKSPACE_LOCKED, call(e, op, "a"));
        }
        w.open(true).install(ConcurrentWorkspace.ids(Collections.singletonList("a")),
                new OperationOptions(true, false, false), new Cancel());
        releaseLock();
    }

    @Test
    public void preparationErrorsAreDiscarded() throws Exception {
        // REQ-WKS-007
        w.offer(p("a"));
        holdLock();
        CountDownLatch asked = new CountDownLatch(1);
        w.onQuery = asked::countDown;
        Engine e = w.open(true);
        FutureTask<String> f = start(() -> call(e, "install", "late"));
        assertTrue("not resolved while preparing", await(asked));
        assertWaiting(f);
        w.offer(p("late"));
        releaseLock();
        assertEquals("ok", await(f));
    }

    @Test
    public void aFailedDownloadWhilePreparingIsTriedAgain() throws Exception {
        // REQ-WKS-007
        w.offer(p("a"));
        AtomicInteger n = new AtomicInteger();
        w.gate = (a, chain) -> {
            if (n.incrementAndGet() == 1) throw new IOException("once");
        };
        assertEquals("ok", call(w.open(true), "install", "a"));
        assertEquals(2, n.get());
    }

    @Test
    public void cancellingEveryWaiterStopsTheDownload() throws Exception {
        // REQ-WKS-008
        w.offer(p("a"));
        CountDownLatch seen = new CountDownLatch(1), stopped = new CountDownLatch(1);
        w.gate = (a, chain) -> {
            seen.countDown();
            try {
                ConcurrentWorkspace.hold(release, chain);
            } catch (IOException ex) {
                stopped.countDown();
                throw ex;
            }
        };
        Cancel one = new Cancel(), two = new Cancel();
        Engine e = w.open(true);
        FutureTask<String> f = start(() -> call(e, "install", Collections.singletonList("a"), one));
        FutureTask<String> g = start(() -> call(e, "install", Collections.singletonList("a"), two));
        assertTrue(await(seen));
        Thread.sleep(100);
        one.cancel();
        assertEquals(ErrorCodes.ERR_PKG_TASK_CANCELLED, await(f));
        two.cancel();
        assertEquals(ErrorCodes.ERR_PKG_TASK_CANCELLED, await(g));
        assertTrue(await(stopped));
        assertEquals(Collections.emptyList(), w.installed());
    }

    @Test
    public void defaultModeCallsTheSourceProviderSerially() throws Exception {
        // REQ-WKS-009
        AtomicInteger now = new AtomicInteger(), most = new AtomicInteger();
        w.onQuery = () -> {
            most.accumulateAndGet(now.incrementAndGet(), Math::max);
            try {
                Thread.sleep(20);
            } catch (InterruptedException ex) {
                throw new IllegalStateException(ex);
            }
            now.decrementAndGet();
        };
        for (String n : Arrays.asList("x", "y", "z")) w.offer(p(n));
        w.offer("{name:'a',version:'1.0.0',deps:['x','y']}");
        w.offer(p("b"));
        assertEquals("ok", call(w.open(false), "install", "a", "b", "z"));
        assertEquals(1, most.get());
    }

    private static final byte[] CONTENT = "streamed content".getBytes(StandardCharsets.UTF_8);

    private static final class HostStream implements StreamArchiveReader {
        final AtomicInteger streams = new AtomicInteger(), opens = new AtomicInteger(), closed = new AtomicInteger();

        @Override public List<String> files() { return Collections.singletonList("data"); }

        @Override public byte[] open(String file, Cancel cancel) {
            opens.incrementAndGet();
            return CONTENT;
        }

        @Override public InputStream openStream(String file, Cancel cancel) {
            streams.incrementAndGet();
            return new ByteArrayInputStream(CONTENT) {
                @Override public void close() { closed.incrementAndGet(); }
            };
        }

        @Override public void close() { }
    }

    @Test
    public void readsAHostStreamOfASourceProvider() throws Exception {
        // REQ-SDK-003
        HostStream s = new HostStream();
        w.provided = s;
        w.offer("{name:'a',version:'1.0.0',type:'self'}");
        assertEquals("ok", call(w.open(false), "install", "a"));
        assertArrayEquals(CONTENT, Files.readAllBytes(new File(w.ws, "pkgs/a/data").toPath()));
        assertTrue(s.streams.get() > 0);
        assertEquals(0, s.opens.get());
        assertEquals(s.streams.get(), s.closed.get());
    }

    @Test
    public void readsAHostStreamOfAnAssetHandler() throws Exception {
        // REQ-SDK-003
        HostStream s = new HostStream();
        w.planner = (r, c) -> new AssetPlanResult(
                Collections.singletonList(new PlannedWrite("pkgs/a/data", s, "data", null, true, false)), null);
        w.offer("{name:'a',version:'1.0.0',type:'mcpack'}");
        assertEquals("ok", call(w.open(false), "install", "a"));
        assertArrayEquals(CONTENT, Files.readAllBytes(new File(w.ws, "pkgs/a/data").toPath()));
        assertTrue(s.streams.get() > 0);
        assertEquals(0, s.opens.get());
    }

    private static byte[] streamed(ArchiveReader r, String file) throws LipException {
        assertTrue(r + " is no StreamArchiveReader", r instanceof StreamArchiveReader);
        try (InputStream in = ((StreamArchiveReader) r).openStream(file, new Cancel())) {
            return in.readAllBytes();
        } catch (IOException e) {
            throw new AssertionError(e);
        }
    }

    @Test
    public void givesAStreamToTheAssetHandler() throws Exception {
        // REQ-SDK-003
        List<byte[]> got = new ArrayList<>();
        w.planner = (r, c) -> {
            got.add(streamed(r.archive(), "data"));
            got.add(r.archive().open("data", c));
            return new AssetPlanResult(Collections.emptyList(), null);
        };
        w.offer("{name:'a',version:'1.0.0',type:'mcpack'}");
        assertEquals("ok", call(w.open(false), "install", "a"));
        assertArrayEquals("a".getBytes(StandardCharsets.UTF_8), got.get(0));
        assertArrayEquals(got.get(1), got.get(0));
    }

    @Test
    public void givesStreamsOfArchiveSources() throws Exception {
        // REQ-SDK-003
        File dir = tmp.newFolder("dir"), zip = tmp.newFile("z.zip");
        PreparedWorkspace.write(new File(dir, "data"), CONTENT);
        Files.write(zip.toPath(), PreparedWorkspace.zip(Collections.singletonMap("data", CONTENT)));
        try (ArchiveSource d = Sources.directory(dir); ArchiveSource z = Sources.zip(zip)) {
            assertArrayEquals(CONTENT, streamed(d, "data"));
            assertArrayEquals(CONTENT, streamed(z, "data"));
        }
    }
}
