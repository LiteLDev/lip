package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.levimc.lip.engine.ConcurrentWorkspace.await;
import static org.levimc.lip.engine.ConcurrentWorkspace.call;
import static org.levimc.lip.engine.ConcurrentWorkspace.start;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.junit.runner.RunWith;
import org.junit.runners.Parameterized;
import org.junit.runners.Parameterized.Parameter;
import org.junit.runners.Parameterized.Parameters;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;

import com.sun.nio.file.ExtendedOpenOption;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStreamReader;
import java.nio.channels.FileChannel;
import java.nio.charset.StandardCharsets;
import java.nio.file.FileSystemException;
import java.nio.file.OpenOption;
import java.nio.file.StandardOpenOption;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;
import java.util.concurrent.TimeUnit;

/**
 * The workspace lock against other processes (lip-workspace(7), "Workspace lock"; REQ-WKS-007, INV-WKS-003). The
 * other process takes the lock as this SDK does, or as lip and the SDKs for Go and C# do: with a share mode of 0 on
 * Windows, and with a flock and a record lock of the open file on Linux.
 */
@RunWith(Parameterized.class)
public class WorkspaceLockTest {
    private static final List<String> OPERATIONS =
            Arrays.asList("install", "uninstall", "setup", "adopt", "recover", "releaseLocalOwner");

    private static final boolean WINDOWS = File.separatorChar == '\\';
    private static final String NATIVE = "import fcntl, struct, sys\n"
            + "f = open(sys.argv[1], 'a')\n"
            + "try:\n"
            + "    fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)\n"
            + "    fcntl.fcntl(f, 37, struct.pack('hhqqi4x', fcntl.F_WRLCK, 0, 0, 0, 0))\n" // F_OFD_SETLK
            + "except OSError:\n"
            + "    sys.exit(print('busy'))\n"
            + "print('held', flush=True)\n"
            + "sys.stdin.read()\n";

    @Parameters(name = "{0}")
    public static List<String> others() {
        if (WINDOWS) return Collections.singletonList("lip");
        return System.getProperty("os.name").equals("Linux") ? Arrays.asList("java", "lip") : Collections.singletonList("java");
    }

    @Parameter
    public String kind;

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private ConcurrentWorkspace w;
    private Process other;

    /** The other process: takes the lock, says whether it got it, and holds it until its input ends. */
    public static void main(String[] args) throws IOException {
        Set<OpenOption> options = new HashSet<>(
                Arrays.asList(StandardOpenOption.CREATE, StandardOpenOption.READ, StandardOpenOption.WRITE));
        if (WINDOWS) {
            options.addAll(Arrays.asList(ExtendedOpenOption.NOSHARE_READ, ExtendedOpenOption.NOSHARE_WRITE,
                    ExtendedOpenOption.NOSHARE_DELETE));
        }
        try (FileChannel lock = FileChannel.open(new File(args[0]).toPath(), options)) {
            boolean held = WINDOWS || lock.tryLock() != null;
            System.out.println(held ? "held" : "busy");
            if (held) System.in.read();
        } catch (FileSystemException e) {
            System.out.println("busy");
        }
    }

    @Before
    public void setUp() throws Exception {
        w = new ConcurrentWorkspace(tmp.getRoot());
        w.offer("{name:'a',version:'1.0.0'}");
    }

    @After
    public void tearDown() throws Exception {
        if (other != null) other.destroyForcibly().waitFor();
    }

    /** Starts the other process, and returns whether it holds the lock. */
    private String startOther() throws Exception {
        String lock = new File(w.ws, ".lip/lock").getPath();
        ProcessBuilder command = kind.equals("lip") && !WINDOWS
                ? new ProcessBuilder("python3", "-c", NATIVE, lock)
                : new ProcessBuilder(new File(System.getProperty("java.home"), "bin/java").getPath(), "-cp",
                        System.getProperty("java.class.path"), WorkspaceLockTest.class.getName(), lock);
        other = command.redirectError(ProcessBuilder.Redirect.INHERIT).start();
        return new BufferedReader(new InputStreamReader(other.getInputStream(), StandardCharsets.UTF_8)).readLine();
    }

    private static void assertWaiting(FutureTask<String> f) throws Exception {
        Thread.sleep(300);
        assertFalse("the call did not wait: " + (f.isDone() ? f.get() : ""), f.isDone());
    }

    @Test
    public void failsAtOnceWhileAnotherProcessHoldsTheLock() throws Exception {
        // REQ-WKS-007
        assertEquals("held", startOther());
        Engine e = w.open(false);
        for (String op : OPERATIONS) assertEquals(op, ErrorCodes.ERR_PKG_WORKSPACE_LOCKED, call(e, op, "a"));
        other.getOutputStream().close();
        other.waitFor();
        assertEquals("ok", call(e, "install", "a"));
    }

    @Test
    public void waitsUntilAnotherProcessReleasesTheLock() throws Exception {
        // REQ-WKS-007
        assertEquals("held", startOther());
        FutureTask<String> f = start(() -> call(w.open(true), "install", "a"));
        assertWaiting(f);
        other.getOutputStream().close();
        assertEquals("ok", await(f));
    }

    @Test
    public void waitsUntilAnotherProcessIsKilled() throws Exception {
        // REQ-WKS-007
        assertEquals("held", startOther());
        FutureTask<String> f = start(() -> call(w.open(true), "recover"));
        assertWaiting(f);
        other.destroyForcibly().waitFor(10, TimeUnit.SECONDS);
        assertEquals("ok", await(f));
    }

    @Test
    public void cancellingWhileAnotherProcessHoldsTheLock() throws Exception {
        // REQ-WKS-007
        assertEquals("held", startOther());
        Engine e = w.open(true);
        for (String op : OPERATIONS) {
            Cancel cancel = new Cancel();
            FutureTask<String> f = start(() -> call(e, op, Collections.singletonList("a"), cancel));
            assertWaiting(f);
            cancel.cancel();
            assertEquals(op, ErrorCodes.ERR_PKG_TASK_CANCELLED, await(f));
        }
    }

    @Test
    public void anotherProcessCannotTakeTheLockOfAnOperation() throws Exception {
        // REQ-WKS-007
        w.offer("{name:'holder',version:'1.0.0',hook:'hold'}");
        CountDownLatch held = new CountDownLatch(1), release = new CountDownLatch(1);
        w.onHook = () -> {
            held.countDown();
            try {
                release.await();
            } catch (InterruptedException e) {
                throw new IllegalStateException(e);
            }
        };
        FutureTask<String> f = start(() -> call(w.open(false), "install", "holder"));
        try {
            await(held);
            assertEquals("busy", startOther());
        } finally {
            release.countDown();
        }
        assertEquals("ok", await(f));
        assertEquals("held", startOther());
    }
}
