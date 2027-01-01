package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.Confirmer;
import org.levimc.lip.GameVersion;
import org.levimc.lip.HookConfirmation;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.HostInternals;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/** Operations on a workspace (workspace 2-7, cli 5.1-5.3, compatibility 3) over local, URL and git sources. */
public class EngineTest {
    private static final String A = "example.com/r/a", B = "example.com/r/b";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private Engine engine;
    private final List<String> log = Collections.synchronizedList(new ArrayList<>());
    private final Reporter listener = TestReporter.to(log);

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        engine = new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")), server.client,
                "android-arm64", null).commandRunner(TestCommands.SH);
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    /** A local directory package with lip.toml and files (path, content, ...); returns its path. */
    private String local(String dir, String id, String version, String entry, String... files) throws Exception {
        File d = new File(tmp.getRoot(), dir);
        write(d, "lip.toml", TestHttps.toml(id, version, entry));
        for (int i = 0; i < files.length; i += 2) write(d, files[i], files[i + 1]);
        return d.getPath();
    }

    private static void write(File dir, String path, String content) throws Exception {
        File f = new File(dir, path);
        f.getParentFile().mkdirs();
        Files.write(f.toPath(), content.getBytes(StandardCharsets.UTF_8));
    }

    private String read(String path) throws Exception {
        return new String(Files.readAllBytes(new File(ws, path).toPath()), StandardCharsets.UTF_8);
    }

    private boolean exists(String path) {
        return new File(ws, path).exists();
    }

    private static String self(String... srcDest) {
        StringBuilder b = new StringBuilder("assets = [{ type = \"self\", place = [");
        for (int i = 0; i < srcDest.length; i += 2) b.append(i == 0 ? "" : ", ").append("{ src = \"").append(srcDest[i])
                .append("\", dest = \"").append(srcDest[i + 1]).append("\" }");
        return b.append("] }]\n").toString();
    }

    private Engine.Plan install(String... s) throws LipException {
        return engine.reporter(listener).installWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private Engine.Plan update(String... s) throws LipException {
        return engine.reporter(listener).updateWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private Engine.Plan uninstall(String... s) throws LipException {
        return engine.reporter(listener).uninstallWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private interface Call {
        void run() throws Exception;
    }

    private static PackageException failure(PackageException.Kind kind, Call call) throws Exception {
        try {
            call.run();
        } catch (PackageException e) {
            assertEquals(e.getMessage(), kind, e.kind);
            return e;
        }
        fail("expected " + kind);
        return null;
    }

    private static List<String> ids(List<InstalledRecord> list) {
        List<String> out = new ArrayList<>();
        for (InstalledRecord p : list) out.add(p.identity() + "@" + p.version());
        return out;
    }

    private String pub(String repo, String version, String entry, String... files) throws Exception {
        String[] all = new String[files.length + 2];
        all[0] = "lip.toml";
        all[1] = TestHttps.toml(repo, version, entry);
        System.arraycopy(files, 0, all, 2, files.length);
        return server.commit(repo, "v" + version, all);
    }

    @Test
    public void placesFilesAndUninstallsWithPreserveAndPurge() throws Exception {
        engine.protectedDirs(Collections.singletonList("mods"));
        server.files.put("example.com/extra.zip", TestHttps.zip("libcool.so", "c"));
        String entry = "preserve = [\"config/*.json\"]\npurge = [\"logs/\", \"cache/*.tmp\"]\n" + self("bin/a.so", "lib/a.so",
                "data/", "res/", "cfg/*.json", "config/").replace("] }]",
                "] }, { type = \"zip\", urls = [\"https://example.com/extra.zip\"], place = [{ src = \"libcool.so\", dest = \"mods/CoolMod/libcool.so\" }] }]");
        String p = local("p1", "example.com/p/one", "1.0.0", entry, "bin/a.so", "a", "data/x.txt", "x", "data/sub/y.txt", "y",
                "cfg/main.json", "new", "cfg/other.json", "o", "cfg/readme.md", "r");
        write(ws, "config/main.json", "user");
        Engine.Plan plan = install(p);
        assertEquals(Collections.singletonList("example.com/p/one@1.0.0"), ids(plan.install()));
        assertEquals("a", read("lib/a.so"));
        assertEquals("y", read("res/sub/y.txt"));
        assertEquals("user", read("config/main.json"));
        assertEquals("o", read("config/other.json"));
        assertEquals("c", read("mods/CoolMod/libcool.so"));
        assertFalse(exists("lip.toml") || exists("res/lip.toml") || exists("config/readme.md"));
        Engine.State s = engine.state();
        InstalledRecord one = s.packages().get(0);
        assertTrue(one.explicit());
        assertEquals(Source.fileUri(p), one.source());
        assertFalse(one.shown().files().contains("config/main.json"));
        assertTrue(one.shown().files().contains("mods/CoolMod/libcool.so"));
        assertFalse(Engine.hasJournal(ws));

        write(ws, "logs/a/b.log", "l");
        write(ws, "cache/b.tmp", "t");
        write(ws, "cache/keep.txt", "k");
        plan = uninstall("EXAMPLE.com/p/one");
        assertEquals(Collections.singletonList("example.com/p/one@1.0.0"), ids(plan.uninstall()));
        assertFalse(exists("lib") || exists("res") || exists("mods/CoolMod") || exists("logs") || exists("cache/b.tmp"));
        assertTrue(exists("mods") && exists("cache/keep.txt") && exists("config/main.json"));
        assertTrue(engine.state().packages().isEmpty());
        assertArrayEquals(new String[] {"lock", "state.json"}, sorted(new File(ws, ".lip").list()));
    }

    private static String[] sorted(String[] a) {
        Arrays.sort(a);
        return a;
    }

    @Test
    public void dependenciesExplicitPackagesAndOrphans() throws Exception {
        pub(B, "1.0.0", self("b.txt", "b.txt"), "b.txt", "b");
        pub(A, "1.0.0", "deps = { \"" + B + "\" = \"1.*\" }\n" + self("a.txt", "a.txt"), "a.txt", "a");
        assertEquals(Arrays.asList(B + "@1.0.0", A + "@1.0.0"), ids(install(A).install()));
        assertFalse(engine.state().packages().get(0).explicit());
        assertTrue(engine.state().packages().get(1).explicit());

        Engine.Plan plan = install(B);
        assertEquals(Collections.singletonList(B), plan.markExplicit());
        assertTrue(plan.install().isEmpty() && plan.uninstall().isEmpty());
        assertEquals(B, failure(PackageException.Kind.ALREADY_EXPLICITLY_INSTALLED, () -> install(B)).argument);
        assertEquals(Collections.singletonList(A + "@1.0.0"), ids(uninstall(A).uninstall()));
        assertTrue(exists("b.txt") && !exists("a.txt"));

        install(A);
        plan = uninstall(B); // still needed by A: only no longer explicit
        assertEquals(Collections.singletonList(B), plan.unmarkExplicit());
        assertTrue(plan.uninstall().isEmpty());
        failure(PackageException.Kind.NOT_EXPLICIT, () -> uninstall(B));
        failure(PackageException.Kind.NOT_INSTALLED, () -> uninstall("example.com/r/zzz"));
        assertEquals(Arrays.asList(A + "@1.0.0", B + "@1.0.0"), ids(uninstall(A).uninstall()));
        assertFalse(exists("a.txt") || exists("b.txt"));
    }

    @Test
    public void aPackageOfAVersionRefSatisfiesItsDependentsWithoutTheNetwork() throws Exception {
        // As the app installs LeviLamina ("<id>#client@<version>") and then mods that need "<id>#client <range>".
        String ll = B + "#client";
        server.commit(B, "v1.1.0", "lip.toml", TestHttps.toml(B, "1.1.0", "").replace("variants.\"\"", "variants.\"client\""));
        install(ll + "@1.1.0");
        String mod = local("m", "example.com/p/mod", "1.0.0", "deps = { \"" + ll + "\" = \"1.*\" }\n" + self("m.txt", "m.txt"), "m.txt", "m");
        String other = local("o", "example.com/p/other", "1.0.0", self("o.txt", "o.txt"), "o.txt", "o");
        install(mod, other);
        server.close(); // offline: B cannot be resolved again
        Engine.Plan plan = uninstall("example.com/p/other");
        assertEquals(Collections.singletonList("example.com/p/other@1.0.0"), ids(plan.uninstall()));
        assertTrue(exists("m.txt") && !exists("o.txt"));
    }

    @Test
    public void theGameOfTheInstanceSatisfiesTheClientGameWhichIsNeverFetched() throws Exception {
        // lip-package(7), "The client game": a virtual package; the instance's game must satisfy the range.
        Engine game = TestGame.on(new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")),
                server.client, "android-arm64", null), "1.21.132.1");
        String mod = local("g", "example.com/p/game-mod", "1.0.0", "deps = { \"github.com/litelDev/Minecraft\" = \">=1.21.130 <1.22.0\" }\n"
                + self("g.txt", "g.txt"), "g.txt", "g");
        game.reporter(listener).install(Collections.singletonList(mod), new OperationOptions(false, false, false), new Cancel());
        assertTrue(exists("g.txt"));
        assertEquals(Collections.singletonList("example.com/p/game-mod"), identities(game.state().packages()));
        for (String r : server.requests) assertFalse(r, r.toLowerCase(java.util.Locale.ROOT).contains("liteldev/minecraft"));
        // An exact patch: 1.21.132.1 is the versions 1.21.132 and 1.21.132-patch.1.
        String patch = local("p", "example.com/p/patch-mod", "1.0.0", "deps = { \"github.com/LiteLDev/minecraft\" = \"1.21.132-patch.1\" }\n");
        game.reporter(listener).install(Collections.singletonList(patch), new OperationOptions(false, false, false), new Cancel());

        Engine old = TestGame.on(new Engine(tmp.newFolder("ws-old"), new Cache(new File(tmp.getRoot(), "cache")),
                server.client, "android-arm64", null), "1.21.120.2");
        // The host is asked for another game, which this one cannot install.
        PackageException e = failure(PackageException.Kind.GAME_VERSION_UNSUPPORTED,
                () -> old.reporter(listener).install(Collections.singletonList(mod), new OperationOptions(false, false, false), new Cancel()));
        assertTrue(e.getMessage(), e.getMessage().contains(">=1.21.130 <1.22.0"));
        assertTrue(game.reporter(listener).installWithPlan(Collections.singletonList("github.com/LiteLDev/minecraft"), new OperationOptions(false, false, false),
                new Cancel()).isEmpty());
    }

    private static List<String> identities(List<InstalledRecord> list) {
        List<String> out = new ArrayList<>();
        for (InstalledRecord p : list) out.add(p.identity());
        return out;
    }

    @Test
    public void updateReplacesOnlyChangedPackages() throws Exception {
        pub(A, "1.0.0", self("a.txt", "a.txt"), "a.txt", "v1");
        install(A);
        assertTrue(update().isEmpty());
        pub(A, "1.1.0", self("a.txt", "a.txt"), "a.txt", "v2");
        Engine.Plan plan = update();
        assertEquals(Collections.singletonList(A + "@1.1.0"), ids(plan.install()));
        assertEquals(Collections.singletonList(A + "@1.0.0"), ids(plan.uninstall()));
        assertEquals("v2", read("a.txt"));
        update(A + "@1.0.0");
        assertEquals("v1", read("a.txt"));
        assertEquals(A + "@1.0.0", engine.state().packages().get(0).source());
        assertTrue(update().isEmpty()); // a ref keeps its commit
        update(A); // without the ref: back to the version tags
        assertEquals("v2", read("a.txt"));
        failure(PackageException.Kind.NOT_INSTALLED, () -> update("example.com/r/zzz"));
    }

    @Test
    public void failingHookUndoesTheWholeOperation() throws Exception {
        String p = local("h", "example.com/p/h", "1.0.0", self("h.txt", "h.txt"), "h.txt", "v1");
        install(p);
        byte[] state = Files.readAllBytes(new File(ws, StateFile.PATH).toPath());
        local("h", "example.com/p/h", "2.0.0", "hooks = { pre_install = [\"echo ran > hook-ran\"], post_install = [\"exit 3\"] }\n"
                + self("h.txt", "h.txt", "n.txt", "deep/n.txt"), "h.txt", "v2", "n.txt", "n");
        assertEquals("example.com/p/h", failure(PackageException.Kind.HOOK_FAILED, () -> update()).argument);
        assertEquals("v1", read("h.txt"));
        assertFalse(exists("deep"));
        assertTrue(exists("hook-ran")); // hook commands are not undone
        assertArrayEquals(state, Files.readAllBytes(new File(ws, StateFile.PATH).toPath()));
        assertFalse(Engine.hasJournal(ws));
        assertArrayEquals(new String[] {".lip", "h.txt", "hook-ran"}, sorted(ws.list()));

        engine.reporter(listener).update(Collections.<String>emptyList(), new OperationOptions(false, true, false), new Cancel()); // scripts off
        assertEquals("v2", read("h.txt"));
        assertEquals("n", read("deep/n.txt"));
    }

    @Test
    public void hooksHashIsTheSha256OfTheJcsText() {
        assertEquals("2f75ce1b4fa20ce894e2dd245d7452c2748fda1e46e5e0ed12a971f7725a4464",
                Hooks.hash(Collections.<String>emptyList(), null, null, Collections.<String>emptyList()));
        assertEquals("38ed4668e27c41879b711f0306faaa243487de47c4e44c029b7591623104ac01",
                Hooks.hash(Collections.singletonList("echo \"hi\" > a\\b"), Collections.singletonList("\u00e9\u4e2d\n\t\u0001</>&"),
                        Collections.<String>emptyList(), Collections.singletonList("rm x")));
    }

    @Test
    public void hookCommandsNeedAConfirmationOncePerHash() throws Exception {
        List<List<HookConfirmation>> asked = new ArrayList<>();
        boolean[] answer = {true};
        Reporter asking = HostInternals.NOOP_REPORTER;
        engine.confirmer(new Confirmer() {
            @Override
            public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) {
                asked.add(packages);
                return answer[0];
            }

            @Override
            public boolean confirmGame(GameVersion currentGame, GameVersion wantedGame, Cancel cancel) {
                String current = Engine.gameVersionString(currentGame), wanted = Engine.gameVersionString(wantedGame);
                return true;
            }
        });
        String hooks = "hooks = { post_install = [\"echo i >> ran\"], pre_uninstall = [\"echo u >> ran\"] }\n";
        String p = local("k", "example.com/p/k", "1.0.0", hooks + self("k.txt", "k.txt"), "k.txt", "v1");
        engine.reporter(asking).install(Collections.singletonList(p), new OperationOptions(false, false, false), new Cancel());
        assertEquals(1, asked.size());
        assertEquals("example.com/p/k", asked.get(0).get(0).identity());
        assertEquals(Collections.singletonList("post_install: echo i >> ran"), asked.get(0).get(0).commands());
        assertEquals("i\n", read("ran"));
        String hash = Hooks.hash(Collections.<String>emptyList(), Collections.singletonList("echo i >> ran"),
                Collections.singletonList("echo u >> ran"), Collections.<String>emptyList());
        assertTrue(read(StateFile.PATH), read(StateFile.PATH).contains("\"hooks_confirmed\": \"" + hash + "\""));

        // The same commands in a new version: confirmed already.
        local("k", "example.com/p/k", "1.0.1", hooks + self("k.txt", "k.txt"), "k.txt", "v2");
        engine.reporter(asking).update(Collections.<String>emptyList(), new OperationOptions(false, false, false), new Cancel());
        assertEquals(1, asked.size());
        assertEquals("i\nu\ni\n", read("ran"));

        // Changed commands: asked again; declined, they do not run, the update goes on, and the old hash stays.
        answer[0] = false;
        String changed = "hooks = { post_install = [\"echo j >> ran\"], pre_uninstall = [\"echo u >> ran\"] }\n";
        local("k", "example.com/p/k", "1.0.2", changed + self("k.txt", "k.txt"), "k.txt", "v3");
        engine.reporter(asking).update(Collections.<String>emptyList(), new OperationOptions(false, false, false), new Cancel());
        assertEquals(2, asked.size());
        assertEquals(1, asked.get(1).size());
        assertFalse(asked.get(1).get(0).uninstall());
        assertEquals("v3", read("k.txt"));
        assertEquals("i\nu\ni\nu\n", read("ran")); // the old version's confirmed uninstall hook ran
        assertTrue(read(StateFile.PATH).contains("\"hooks_confirmed\": \"" + hash + "\""));

        // Uninstalling it would run a command of an unconfirmed hash: asked; declined, nothing runs.
        engine.reporter(asking).uninstall(Collections.singletonList("example.com/p/k"), new OperationOptions(false, false, false), new Cancel());
        assertEquals(3, asked.size());
        assertTrue(asked.get(2).get(0).uninstall());
        assertEquals(Collections.singletonList("pre_uninstall: echo u >> ran"), asked.get(2).get(0).commands());
        assertEquals("i\nu\ni\nu\n", read("ran"));
        assertFalse(exists("k.txt"));

        // With scripts off nothing is asked and nothing is recorded.
        engine.reporter(asking).install(Collections.singletonList(p), new OperationOptions(false, true, false), new Cancel());
        assertEquals(3, asked.size());
        assertFalse(read(StateFile.PATH).contains("hooks_confirmed"));
    }

    @Test
    public void hookOutputGoesToTheLog() throws Exception {
        assumeTrue(!isWindows());
        String p = local("e", "example.com/p/e", "1.0.0",
                "hooks = { post_install = [\"echo to-out; echo to-err >&2; echo again-out\"] }\n" + self("e.txt", "e.txt"),
                "e.txt", "e");
        List<String> lines = Collections.synchronizedList(new ArrayList<>());
        engine.reporter(TestReporter.leveled(lines)).install(Collections.singletonList(p), new OperationOptions(false, false, false), new Cancel());
        // The host's runner passes the lines of both streams; this one's go to the log as info lines.
        assertTrue(lines.toString(), lines.contains("INFO to-out"));
        assertTrue(lines.toString(), lines.contains("INFO again-out"));
        assertTrue(lines.toString(), lines.contains("INFO to-err"));
        assertTrue(lines.indexOf("INFO to-out") < lines.indexOf("INFO again-out"));
    }

    @Test
    public void hookCommandsRunWithShInTheWorkspace() throws Exception {
        assumeTrue(!isWindows());
        String p = local("w", "example.com/p/w", "1.0.0",
                "hooks = { post_install = [\"pwd > where; echo \\\"$0\\\" > shell\"] }\n" + self("w.txt", "w.txt"),
                "w.txt", "w");
        install(p);
        assertEquals(ws.getCanonicalPath(), new File(read("where").trim()).getCanonicalPath());
        assertEquals("sh", read("shell").trim());
    }

    @Test
    public void cancellingKillsTheHookAndItsDescendantsAndUndoes() throws Exception {
        assumeTrue(!isWindows());
        String p = local("c", "example.com/p/c", "1.0.0",
                "hooks = { post_install = [\"sh -c 'sleep 60 & echo $! > grandchild.pid; sleep 62' & echo $! > child.pid; sleep 61\"] }\n"
                        + self("c.txt", "c.txt"), "c.txt", "c");
        Cancel cancel = new Cancel();
        Thread t = new Thread(() -> {
            for (int i = 0; i < 200 && !(exists("child.pid") && exists("grandchild.pid")); i++) sleep(50);
            sleep(200);
            cancel.cancel();
        });
        t.start();
        long start = System.nanoTime();
        try {
            engine.reporter(listener).install(Collections.singletonList(p), new OperationOptions(false, false, false), cancel);
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.CANCELLED, e.kind);
        }
        assertTrue(System.nanoTime() - start < 20_000_000_000L);
        assertFalse(exists("c.txt"));
        assertTrue(engine.state().packages().isEmpty());
        for (String f : new String[] {"child.pid", "grandchild.pid"}) {
            long pid = Long.parseLong(read(f).trim());
            boolean alive = true;
            for (int i = 0; i < 100 && alive; i++) {
                alive = ProcessHandle.of(pid).map(ProcessHandle::isAlive).orElse(false);
                if (alive) sleep(50);
            }
            assertFalse(f + " " + pid + " is still running", alive);
        }
        failure(PackageException.Kind.TIMEOUT, () -> engine.reporter(listener).install(Collections.singletonList(p), new OperationOptions(false, false, false),
                new Cancel().withTimeout(500)));
    }

    private static boolean isWindows() {
        return System.getProperty("os.name", "").toLowerCase(java.util.Locale.ROOT).startsWith("windows");
    }

    private static void sleep(long ms) {
        try {
            Thread.sleep(ms);
        } catch (InterruptedException e) {
            throw new RuntimeException(e);
        }
    }

    @Test
    public void earlyFailuresChangeNothingAndRunNoHook() throws Exception {
        install(local("x", "example.com/p/x", "1.0.0", self("s.txt", "shared.txt"), "s.txt", "x"));
        byte[] state = Files.readAllBytes(new File(ws, StateFile.PATH).toPath());
        String hook = "hooks = { pre_install = [\"touch marker\"] }\n";
        failure(PackageException.Kind.CONFLICT, () -> install(local("y", "example.com/p/y", "1.0.0",
                hook + self("y.txt", "y.txt", "s.txt", "shared.txt"), "s.txt", "y", "y.txt", "y")));
        failure(PackageException.Kind.CONFLICT, () -> install(local("z", "example.com/p/z", "1.0.0",
                hook + self("z.txt", ".lip/z.txt"), "z.txt", "z")));
        failure(PackageException.Kind.CONFLICT, () -> install(local("d", "example.com/p/d", "1.0.0",
                hook + self("d.txt", "shared.txt/d.txt"), "d.txt", "d")));
        failure(PackageException.Kind.INVALID_PACKAGE, () -> install(local("m", "example.com/p/m", "1.0.0",
                hook + self("missing.txt", "m.txt"))));
        assertFalse(exists("marker") || exists("y.txt"));
        assertEquals("x", read("shared.txt"));
        assertArrayEquals(state, Files.readAllBytes(new File(ws, StateFile.PATH).toPath()));
    }

    @Test
    public void lockedWorkspaceFailsAtOnce() throws Exception {
        try (Journal j = Journal.lock(ws)) {
            failure(PackageException.Kind.WORKSPACE_LOCKED, () -> install(local("l", "example.com/p/l", "1.0.0", "")));
            // the refused attempt must not release the process's fcntl lock: another process still cannot take it
            Process p = new ProcessBuilder(TestCommands.program("python3"), "-c", "import fcntl,sys; fcntl.lockf(open(sys.argv[1], 'w'), "
                    + "fcntl.LOCK_EX | fcntl.LOCK_NB)", new File(ws, ".lip/lock").getPath()).start();
            assumeTrue(p.waitFor() != 127);
            assertTrue(p.exitValue() != 0);
        }
        install(local("l", "example.com/p/l", "1.0.0", ""));
    }

    @Test
    public void nothingIsDeletedThroughALink() throws Exception {
        install(local("k", "example.com/p/k", "1.0.0", "purge = [\"data/sub/\", \"data/*.log\"]\n" + self("a.txt", "data/a.txt"),
                "a.txt", "a"));
        File outside = tmp.newFolder("outside");
        write(outside, "a.txt", "mine");
        write(outside, "x.log", "mine");
        write(outside, "sub/s.txt", "mine");
        File data = new File(ws, "data");
        new File(data, "a.txt").delete();
        data.delete();
        Files.createSymbolicLink(data.toPath(), outside.toPath());
        uninstall("example.com/p/k");
        assertArrayEquals(new String[] {"a.txt", "sub", "x.log"}, sorted(outside.list()));
        assertEquals("mine", new String(Files.readAllBytes(new File(outside, "sub/s.txt").toPath()), StandardCharsets.UTF_8));
        failure(PackageException.Kind.CONFLICT, () -> install(local("u", "example.com/p/u", "1.0.0", self("u.txt", ".LIP/u.txt"), "u.txt", "u")));
    }

    @Test
    public void aNewFileOfAnInstalledPackageIsAnUpdate() throws Exception {
        install(local("f1", "example.com/p/f", "1.0.0", self("f.txt", "f.txt"), "f.txt", "1"));
        String f2 = local("f2", "example.com/p/f", "2.0.0", self("f.txt", "f.txt"), "f.txt", "2");
        assertEquals(f2, failure(PackageException.Kind.ALREADY_EXPLICITLY_INSTALLED, () -> install(f2)).argument);
        Engine.Plan plan = update(f2);
        assertEquals(Collections.singletonList("example.com/p/f@2.0.0"), ids(plan.install()));
        assertEquals("2", read("f.txt"));
        assertEquals(Source.fileUri(f2), engine.state().packages().get(0).source());
    }

    @Test
    public void aFailedStateRenameIsUndone() throws Exception {
        String p = local("r", "example.com/p/r", "1.0.0",
                "hooks = { post_install = [\"rm -f .lip/state.json && mkdir -p .lip/state.json/x\"] }\n" + self("r.txt", "r.txt"), "r.txt", "r");
        failure(PackageException.Kind.IO, () -> install(p));
        assertFalse(exists("r.txt") || exists("mods") || Engine.hasJournal(ws) || exists(".lip/state.json.tmp"));
    }

    @Test
    public void toothLockBecomesTheStateFile() throws Exception {
        String t = "example.com/r/t", commit = server.commit(t, "v1.0.0", "tooth.json", "{}");
        String tooth = "{\"format_version\": 3, \"format_uuid\": \"289f771f-2c9a-4d73-9f3f-8492495a924d\", \"tooth\": \"" + t
                + "\", \"version\": \"1.0.0\", \"info\": {}, \"variants\": [{\"platform\": \"android-*\"}]}";
        write(ws, "tooth_lock.json", "{\"format_version\": 3, \"packages\": [{\"manifest\": " + tooth + ", \"variant\": \"\","
                + " \"locked\": true, \"files\": [\"plugins/t.txt\", \"" + new File(ws, "plugins/u.txt").getAbsolutePath().replace("\\", "\\\\")
                + "\", \"/elsewhere/x\"]}, {\"manifest\": " + tooth.replace("android-*", "win-*") + ", \"variant\": \"\","
                + " \"locked\": true, \"files\": []}]}");
        write(ws, "plugins/t.txt", "t");
        InstalledRecord p = engine.state().packages().get(0);
        assertEquals(1, engine.state().packages().size());
        assertEquals(Arrays.asList("plugins/t.txt", "plugins/u.txt"), p.shown().files());
        assertNull(p.commit());
        assertTrue(p.explicit());
        assertEquals("{\"side\":\"client\",\"platform\":\"android-arm64\"}",
                p.manifest().getAsJsonObject("variants").getAsJsonArray("").get(0).toString());

        install(local("o", "example.com/p/o", "1.0.0", ""));
        assertFalse(exists("tooth_lock.json"));
        assertTrue(read(".lip/state.json").startsWith("{\n  \"format\": 4,\n  \"side\": \"client\",\n  \"platform\": \"android-arm64\","));
        p = engine.state().packages().get(1); // installation order: example.com/p/o first
        assertEquals(t, p.identity());
        assertEquals(commit, p.commit());
        uninstall(t);
        assertFalse(exists("plugins/t.txt"));
    }

    @Test
    public void purgeSeesWhatAnEarlierHookCreated() throws Exception {
        assumeTrue(!isWindows());
        String a = local("pa", "example.com/p/a", "1.0.0", "purge = [\"gen/*.tmp\"]\n" + self("a.txt", "a/a.txt"), "a.txt", "a");
        String b = local("pb", "example.com/p/b", "1.0.0",
                "hooks = { post_uninstall = [\"mkdir -p gen && echo x > gen/x.tmp\"] }\n" + self("b.txt", "b/b.txt"), "b.txt", "b");
        String c = local("pc", "example.com/p/c", "1.0.0", "purge = [\"old/\"]\n" + self("c.txt", "c/c.txt"), "c.txt", "c");
        install(a, b, c);
        write(ws, "old/sub/o.txt", "o");
        uninstall("example.com/p/a", "example.com/p/b", "example.com/p/c");
        for (String d : new String[] {"a", "b", "c", "gen", "old"}) assertFalse(d, exists(d));
    }

    @Test
    public void dryRunNamesTheHookCommands() throws Exception {
        String p = local("dh", "example.com/p/dh", "1.0.0", "hooks = { post_install = [\"echo dry-hook\"] }\n");
        engine.reporter(listener).install(Collections.singletonList(p), new OperationOptions(true, true, false), new Cancel());
        assertFalse(log.toString(), log.toString().contains("dry-hook"));
        engine.reporter(listener).install(Collections.singletonList(p), new OperationOptions(true, false, false), new Cancel());
        assertTrue(log.toString(), log.toString().contains("echo dry-hook"));
    }
}
