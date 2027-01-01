package org.levimc.lip;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import okhttp3.OkHttpClient;
import org.junit.After;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.internal.engine.TestHttps;
import org.levimc.lip.internal.engine.TestReporter;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CyclicBarrier;
import java.util.concurrent.FutureTask;
import java.util.concurrent.TimeUnit;

/** Creating a {@link Lip} and using one for several workspaces (lip-sdk(3), "Lip", "Host"). */
public class LipTest {
    private static final OperationOptions RUN = new OperationOptions(false, false, false);
    private static final Profile SERVER = new Profile("server", "win-x64");

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private final OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
        throw new IOException("no network in this test: " + chain.request().url());
    }).build();
    private TestHttps server;

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    private static String toml(String id, String version, String entry) {
        return "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n" + entry + "\n";
    }

    private static String places(String file) {
        return "assets = [{ type = \"self\", place = [{ src = \"data\", dest = \"" + file + "\" }] }]";
    }

    /** A package directory; its only file is placed at {@code <name>}, and {@code hook} runs after its installation. */
    private String localPackage(String name, String hook) throws IOException {
        File dir = tmp.newFolder();
        String entry = places(name) + (hook == null ? "" : "\nhooks = { post_install = [\"" + hook + "\"] }");
        Files.write(new File(dir, "lip.toml").toPath(), toml("example.com/" + name, "1.0.0", entry).getBytes(StandardCharsets.UTF_8));
        Files.write(new File(dir, "data").toPath(), name.getBytes(StandardCharsets.UTF_8));
        return dir.getPath();
    }

    private static List<String> one(String s) {
        return Collections.singletonList(s);
    }

    private static List<String> explicit(Lip lip, File workspace) throws LipException {
        return lip.list(workspace, new Cancel()).explicit();
    }

    // REQ-SDK-004: a plan of one workspace serves the next operation on it, and no other workspace.
    @Test
    public void twoWorkspacesInTurn() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        String mod = "example.com/o/mod", other = "example.com/o/other";
        server.commit(mod, "v1.0.0", "lip.toml", toml(mod, "1.0.0", places("mod")), "data", "1");
        server.commit(other, "v1.0.0", "lip.toml", toml(other, "1.0.0", places("other")), "data", "o");
        Lip lip = new Lip(new Host(new Environment("lip", "test", tmp.newFolder("cache"), server.client), SERVER));
        File first = tmp.newFolder("first"), second = tmp.newFolder("second");
        lip.install(first, one(localPackage("a", null)), RUN, new Cancel());
        lip.install(second, one(localPackage("b", null)), RUN, new Cancel());

        assertEquals("1.0.0", lip.plan(first, one(mod), false, new Cancel()).get(0).version());
        server.commit(mod, "v1.1.0", "lip.toml", toml(mod, "1.1.0", places("mod")), "data", "2");
        lip.install(second, Arrays.asList(mod, other), RUN, new Cancel());
        lip.install(first, one(mod), RUN, new Cancel());

        // The second workspace reads the versions itself; the first has the version that its plan showed.
        assertEquals(Arrays.asList("example.com/b@1.0.0", mod + "@1.1.0", other + "@1.0.0"), explicit(lip, second));
        assertEquals(Arrays.asList("example.com/a@1.0.0", mod + "@1.0.0"), explicit(lip, first));
        assertEquals("1", new String(Files.readAllBytes(new File(first, "mod").toPath()), StandardCharsets.UTF_8));
        assertEquals("2", new String(Files.readAllBytes(new File(second, "mod").toPath()), StandardCharsets.UTF_8));
        assertFalse(new File(first, "other").exists());

        // What the plan read served one operation.
        lip.update(first, one(mod), RUN, new Cancel());
        assertEquals(Arrays.asList("example.com/a@1.0.0", mod + "@1.1.0"), explicit(lip, first));
    }

    // REQ-SDK-004: each installation waits in its hook command, holding its workspace lock, for the other's.
    @Test
    public void twoWorkspacesAtTheSameTime() throws Exception {
        for (boolean concurrent : new boolean[] {false, true}) {
            CyclicBarrier both = new CyclicBarrier(2);
            CommandRunner runner = (directory, command, env, output, cancel) -> {
                try {
                    both.await(20, TimeUnit.SECONDS);
                    return 0;
                } catch (Exception e) {
                    return 1;
                }
            };
            Lip lip = new Lip(new Host(new Environment("lip", "test", tmp.newFolder(), offline),
                    new Profile("server", "win-x64", false, null, concurrent), null, null, runner, null, null, null, null));
            List<FutureTask<Void>> installs = new ArrayList<>();
            List<File> workspaces = Arrays.asList(tmp.newFolder(), tmp.newFolder());
            for (int i = 0; i < 2; i++) {
                File workspace = workspaces.get(i);
                List<String> source = one(localPackage("p" + i, "wait"));
                installs.add(ConcurrentWorkspace.start(() -> {
                    lip.install(workspace, source, RUN, new Cancel());
                    return null;
                }));
            }
            for (FutureTask<Void> install : installs) install.get(60, TimeUnit.SECONDS);
            for (int i = 0; i < 2; i++) assertEquals(one("example.com/p" + i + "@1.0.0"), explicit(lip, workspaces.get(i)));
        }
    }

    private void invalid(String what, Host host) {
        try {
            new Lip(host);
            fail(what);
        } catch (LipException e) {
            assertEquals(what, ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.code());
        }
    }

    // REQ-SDK-005
    @Test
    public void invalidHostsAreRejected() throws Exception {
        File cache = new File(tmp.getRoot(), "cache");
        Environment env = new Environment("lip", "test", cache, offline);
        invalid("no host", null);
        invalid("no environment", new Host(null, SERVER));
        invalid("no profile", new Host(env, null));
        invalid("no cache directory", new Host(new Environment("lip", "test", null, offline), SERVER));
        invalid("an empty cache directory", new Host(new Environment("lip", "test", new File(""), offline), SERVER));
        invalid("no transport", new Host(new Environment("lip", "test", cache, null), SERVER));
        for (String side : new String[] {"desktop", "Server", "", null}) {
            invalid("the side " + side, new Host(env, new Profile(side, "win-x64")));
        }
        for (String platform : new String[] {"", null}) {
            invalid("the platform " + platform, new Host(env, new Profile("client", platform)));
        }
        assertNotNull(new Lip(new Host(env, new Profile("client", "android-arm64"))));
        assertNotNull(new Lip(new Host(new Environment(null, null, cache, offline), SERVER)));
        assertFalse("creating a Lip writes nothing", cache.exists());
    }

    @Test
    public void everyLipNamesItsOwnHost() throws Exception {
        File cache = tmp.newFolder();
        String hooked = localPackage("hooked", "echo");
        List<Lip> lips = new ArrayList<>();
        for (String name : Arrays.asList("First", "Second", "")) lips.add(new Lip(new Host(new Environment(name, "", cache, offline), SERVER)));
        List<String> names = Arrays.asList("First", "Second", "lip");
        for (int i = 0; i < names.size(); i++) {
            File workspace = tmp.newFolder();
            try {
                lips.get(i).install(workspace, one(hooked), RUN, new Cancel());
                fail("no command runner");
            } catch (LipException e) {
                assertTrue(e.getMessage(), e.getMessage().contains(names.get(i) + " runs no commands"));
            }
            Files.createDirectories(new File(workspace, ".lip").toPath());
            Files.write(new File(workspace, Lip.STATE_FILE_NAME).toPath(), new byte[] {'{', '}'});
            try {
                lips.get(i).list(workspace, new Cancel());
                fail("a broken state file");
            } catch (LipException e) {
                assertEquals(ErrorCodes.ERR_PKG_INVALID_STATE, e.code());
                assertTrue(e.getMessage(), e.getMessage().contains(names.get(i) + " cannot tell"));
            }
        }
    }

    @Test
    public void theOtherOperations() throws Exception {
        File cache = tmp.newFolder("cache"), workspace = tmp.newFolder("ws");
        Files.write(new File(cache, "blob").toPath(), new byte[7]);
        List<String> messages = new CopyOnWriteArrayList<>();
        Lip lip = new Lip(new Host(new Environment("lip", "test", cache, offline), SERVER, null, null, null,
                TestReporter.to(messages), null, null, null));
        Cancel cancel = new Cancel();

        LocalPackage read = lip.readLocal(new File(localPackage("x", null)), cancel);
        assertEquals("example.com/x", read.id());
        assertEquals("1.0.0", read.version());
        assertEquals("package", read.type());
        assertEquals(read, new LocalPackage(read.id(), read.version(), read.name(), read.type(), read.manifest()));
        File stored = lip.store(workspace, read, cancel);
        assertEquals(new File(workspace, ".lip/local").getCanonicalFile(), stored.getParentFile().getCanonicalFile());
        lip.install(workspace, one(stored.getPath()), RUN, cancel);
        InstalledPackage installed = lip.packages(workspace, cancel).get(0);
        assertEquals("example.com/x", installed.identity());
        assertEquals(one("x"), installed.files());
        assertEquals("example.com/x", Lip.readState(workspace).packages().get(0).manifest().id());
        assertEquals(null, lip.game(workspace, cancel));
        assertEquals(Collections.emptyList(), lip.adopt(workspace, cancel));

        assertFalse(lip.hasJournal(workspace, cancel));
        Files.write(new File(workspace, Lip.JOURNAL_FILE_NAME).toPath(),
                "{\"op\":\"Begin\",\"path\":\"\",\"to\":\"2026-01-01T00:00:00Z\"}\n".getBytes(StandardCharsets.UTF_8));
        assertTrue(lip.hasJournal(workspace, cancel));
        lip.recover(workspace, cancel);
        assertFalse(lip.hasJournal(workspace, cancel));
        assertTrue(new File(workspace, Lip.LOCK_FILE_NAME).isFile());

        assertFalse(lip.releaseLocalOwner(workspace, "../x/", cancel));
        lip.uninstall(workspace, one("example.com/x"), RUN, cancel);
        assertEquals(Collections.emptyList(), lip.packages(workspace, cancel));

        assertTrue(lip.cacheSize(cancel) >= 7);
        lip.cacheClean(cancel);
        assertEquals(0, lip.cacheSize(cancel));
        try {
            lip.list(null, cancel);
            fail("no workspace");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.code());
        }
    }

    @Test
    public void aLocalPackageWithoutAnArchiveIsStoredWithItsManifest() throws Exception {
        Lip lip = new Lip(new Host(new Environment("lip", "test", tmp.newFolder("cache"), offline), SERVER));
        byte[] manifest = toml("example.com/made", "1.0.0", "").getBytes(StandardCharsets.UTF_8);
        LocalPackage made = new LocalPackage("example.com/made", "1.0.0", null, "package", manifest);
        manifest[0] = 'x';
        assertEquals('f', made.manifest()[0]);
        File workspace = tmp.newFolder("ws");
        try (StreamArchiveReader archive = Lip.openZip(lip.store(workspace, made, new Cancel()))) {
            assertEquals(one("lip.toml"), archive.files());
            assertArrayEquals(made.manifest(), archive.open("lip.toml", null));
        }
    }
}
