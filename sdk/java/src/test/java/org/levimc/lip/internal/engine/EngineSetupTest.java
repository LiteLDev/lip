package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Confirmer;
import org.levimc.lip.Environment;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.GameVersion;
import org.levimc.lip.HookConfirmation;
import org.levimc.lip.Host;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Profile;
import org.levimc.lip.Reporter;
import org.levimc.lip.SetupPlan;
import org.levimc.lip.SetupRequest;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * Integration tests for {@link Engine#planSetup} and {@link Engine#setup}
 * (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd, "Workspace setup").
 */
public class EngineSetupTest {
    private static final String LL = "github.com/LiteLDev/LeviLamina";
    private static final String SERVER_BUILDS_PATH = "levimc.org/api/v5/mc/bds/versions/index.json";
    private static final String LL_CATALOG_PATH = "levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json";

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private TestHttps server;
    private File ws;
    private File cacheDir;
    private TestGame game;
    private final List<String> gameAsks = new ArrayList<>();
    private final List<List<HookConfirmation>> hookAsks = new ArrayList<>();
    private final AtomicBoolean allowGame = new AtomicBoolean(true);
    private final AtomicBoolean allowHooks = new AtomicBoolean(true);

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        cacheDir = new File(tmp.getRoot(), "cache");
        game = TestGame.installable(null);

        // Server game builds list: 1.21.140.2 (newest release), 1.21.130.4 (older release), 1.21.150.1-preview excluded
        server.files.put(SERVER_BUILDS_PATH,
                ("{\"server/win-x64\": [\"1.21.140.2\", \"1.21.130.4\"],"
                        + " \"server/linux-x64\": [\"1.21.140.2\", \"1.21.130.4\"]}")
                        .getBytes(StandardCharsets.UTF_8));

        // LeviLamina git tags: 1.0.0 (for 1.21.130) and 2.0.0 (for 1.21.140)
        server.commit(LL, "v1.0.0",
                "lip.toml", serverToml(LL, "1.0.0", "deps = { minecraft = \"1.21.130\" }\n", "ll.txt"),
                "ll.txt", "ll-1.0.0");
        server.commit(LL, "v2.0.0",
                "lip.toml", serverToml(LL, "2.0.0", "deps = { minecraft = \"1.21.140\" }\n", "ll.txt"),
                "ll.txt", "ll-2.0.0");

        // LeviLamina catalogue detail (lists 2.0.0 for 1.21.140 and 1.0.0 for 1.21.130)
        server.files.put(LL_CATALOG_PATH, ("{"
                + "\"id\":\"github.com/LiteLDev/LeviLamina\","
                + "\"versions\":["
                + "{\"version\":\"2.0.0\",\"format\":4,\"games\":{\"server\":[\"1.21.140\"]},"
                + "\"variants\":{\"\": [{\"side\":\"server\",\"platform\":\"win-x64\",\"deps\":{\"github.com/LiteLDev/minecraft\":\"1.21.140\"}}]}},"
                + "{\"version\":\"1.0.0\",\"format\":4,\"games\":{\"server\":[\"1.21.130\"]},"
                + "\"variants\":{\"\": [{\"side\":\"server\",\"platform\":\"win-x64\",\"deps\":{\"github.com/LiteLDev/minecraft\":\"1.21.130\"}}]}}"
                + "]}").getBytes(StandardCharsets.UTF_8));

        // Mods for kept / leftOut / extraRequests scenarios
        server.commit("example.com/m/compat", "v1.0.0",
                "lip.toml", serverToml("example.com/m/compat", "1.0.0",
                        "deps = { minecraft = \">=1.21.130 <1.22.0\" }\n", "compat.txt"),
                "compat.txt", "compat");
        server.commit("example.com/m/oldonly", "v1.0.0",
                "lip.toml", serverToml("example.com/m/oldonly", "1.0.0",
                        "deps = { minecraft = \"1.21.130\" }\n", "oldonly.txt"),
                "oldonly.txt", "oldonly");
        server.commit("example.com/m/needll", "v1.0.0",
                "lip.toml", serverToml("example.com/m/needll", "1.0.0",
                        "deps = { \"github.com/LiteLDev/LeviLamina\" = \">=1.0.0\" }\n", "needll.txt"),
                "needll.txt", "needll");
        server.commit("example.com/m/extra", "v1.0.0",
                "lip.toml", serverToml("example.com/m/extra", "1.0.0",
                        "deps = { minecraft = \"1.21.140\" }\n", "extra.txt"),
                "extra.txt", "extra");
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    private static String serverToml(String id, String version, String extra, String file) {
        return "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + extra
                + "assets = [{ type = \"self\", place = [{ src = \"" + file + "\", dest = \"" + file + "\" }] }]\n";
    }

    private Engine openEngine() throws LipException {
        Confirmer confirmer = new Confirmer() {
            @Override
            public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) {
                hookAsks.add(packages);
                return allowHooks.get();
            }

            @Override
            public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) {
                gameAsks.add((current == null ? "null" : current.build()) + " -> " + wanted.build());
                return allowGame.get();
            }
        };
        Reporter reporter = TestReporter.to(new ArrayList<>());
        return new Engines(new Host(new Environment("lip", "test", cacheDir, server.client), new Profile("server", "win-x64"),
                null, game, TestCommands.SH, reporter, confirmer, null, null)).of(ws);
    }

    @Test
    public void planSetupAutoSelectsGameWithoutModifyingWorkspaceOrCallingConfirmer() throws Exception {
        Engine engine = openEngine();
        SetupPlan plan = engine.planSetup(new SetupRequest(null, "windows", false, null, null), new Cancel());
        assertTrue(plan.leftOut().isEmpty());
        assertEquals(1, plan.packages().size());
        assertEquals("github.com/LiteLDev/minecraft", plan.packages().get(0).identity());
        assertEquals("install", plan.packages().get(0).action());
        assertEquals("1.21.140", plan.packages().get(0).game().release());
        assertTrue("planSetup must never call confirmGame", gameAsks.isEmpty());
        assertTrue("planSetup must never call confirmHooks", hookAsks.isEmpty());
        assertFalse(new File(ws, ".lip/state.json").exists());
    }

    @Test
    public void setupWithAutoLoaderAndGameInstallsGameThenLoader() throws Exception {
        Engine engine = openEngine();
        SetupRequest req = new SetupRequest(null, "", true, null, null);
        SetupPlan plan = engine.planSetup(req, new Cancel());
        assertEquals(2, plan.packages().size());
        assertEquals("github.com/LiteLDev/minecraft", plan.packages().get(0).identity());
        assertEquals(LL, plan.packages().get(1).identity());
        assertEquals("2.0.0", plan.packages().get(1).version());
        assertTrue(gameAsks.isEmpty());

        engine.setup(req, new OperationOptions(false, false, false), new Cancel());
        assertEquals(Collections.singletonList("null -> 1.21.140.2"), gameAsks);
        assertEquals("1.21.140-patch.2", game.game);
        assertTrue(new File(ws, "ll.txt").isFile());
        assertEquals(Collections.singletonList(LL + "@2.0.0"), engine.list(new Cancel()).explicit());
    }

    @Test
    public void setupLinuxWithLoaderFailsImmediately() throws Exception {
        Engine engine = openEngine();
        try {
            engine.planSetup(new SetupRequest(null, "linux", true, null, null), new Cancel());
            fail("linux with loader must fail");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_LL_NO_COMPATIBLE_VERSION, e.code());
        }
        assertTrue(gameAsks.isEmpty());
        assertFalse(new File(ws, ".lip/state.json").exists());
    }

    @Test
    public void setupDeclinedByConfirmGameChangesNothing() throws Exception {
        allowGame.set(false);
        Engine engine = openEngine();
        try {
            engine.setup(new SetupRequest("1.21.140", "windows", true, "2.0.0", null),
                    new OperationOptions(false, false, false), new Cancel());
            fail("declined confirmGame must fail");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED, e.code());
        }
        assertEquals(1, gameAsks.size());
        assertEquals(null, game.game);
        assertFalse(new File(ws, "ll.txt").exists());
        assertFalse(new File(ws, ".lip/state.json").exists());
    }

    @Test
    public void setupDryRunChangesNothingAndDoesNotConfirm() throws Exception {
        allowGame.set(false);
        Engine engine = openEngine();
        engine.setup(new SetupRequest("1.21.140", "windows", true, "2.0.0", null),
                new OperationOptions(true, false, false), new Cancel());
        assertTrue(gameAsks.isEmpty());
        assertEquals(null, game.game);
        assertFalse(new File(ws, "ll.txt").exists());
    }

    @Test
    public void planSetupAndSetupIdentifyAndDropLeftOutKeptPackagesAndInstallExtras() throws Exception {
        Engine engine = openEngine();
        // Initial setup on 1.21.130 with LeviLamina 1.0.0 + compat + oldonly
        engine.setup(new SetupRequest("1.21.130", "windows", true, "1.0.0",
                        Arrays.asList("example.com/m/compat", "example.com/m/oldonly")),
                new OperationOptions(false, false, false), new Cancel());
        assertTrue(new File(ws, "compat.txt").isFile());
        assertTrue(new File(ws, "oldonly.txt").isFile());
        gameAsks.clear();

        // Now planSetup upgrading to 1.21.140 with LeviLamina 2.0.0 + extra:
        // oldonly is incompatible with 1.21.140 -> appears in leftOut; compat is kept; extra is installed.
        SetupRequest upgrade = new SetupRequest("1.21.140", "windows", true, "2.0.0",
                Collections.singletonList("example.com/m/extra"));
        SetupPlan plan = engine.planSetup(upgrade, new Cancel());
        assertEquals(Collections.singletonList("example.com/m/oldonly"), plan.leftOut());
        assertTrue("planSetup must not prompt", gameAsks.isEmpty());
        assertTrue("oldonly still on disk after planSetup", new File(ws, "oldonly.txt").isFile());

        // Execute setup: drops oldonly without prompting about leftOut, upgrades game + loader, installs extra, keeps compat.
        engine.setup(upgrade, new OperationOptions(false, false, false), new Cancel());
        assertEquals(1, gameAsks.size());
        assertEquals("1.21.140-patch.2", game.game);
        assertFalse("leftOut package must be uninstalled", new File(ws, "oldonly.txt").exists());
        assertTrue("compatible kept package must remain", new File(ws, "compat.txt").isFile());
        assertTrue("extraRequest package must be installed", new File(ws, "extra.txt").isFile());
        List<String> explicit = engine.list(new Cancel()).explicit();
        assertTrue(explicit.contains(LL + "@2.0.0"));
        assertTrue(explicit.contains("example.com/m/compat@1.0.0"));
        assertTrue(explicit.contains("example.com/m/extra@1.0.0"));
        assertFalse(explicit.contains("example.com/m/oldonly@1.0.0"));
    }

    @Test
    public void setupWithoutLoaderDropsPreviousLoaderAndDependentKeptPackages() throws Exception {
        Engine engine = openEngine();
        engine.setup(new SetupRequest("1.21.130", "windows", true, "1.0.0",
                        Arrays.asList("example.com/m/compat", "example.com/m/needll")),
                new OperationOptions(false, false, false), new Cancel());
        assertTrue(new File(ws, "ll.txt").isFile());
        assertTrue(new File(ws, "needll.txt").isFile());
        gameAsks.clear();
        game.calls.clear();

        // Re-setup on SAME game 1.21.130 (windows) WITHOUT loader -> must NOT re-install game, must drop LL & needll.
        SetupRequest noLoader = new SetupRequest("1.21.130", "windows", false, null, null);
        SetupPlan plan = engine.planSetup(noLoader, new Cancel());
        assertEquals(Collections.singletonList("example.com/m/needll"), plan.leftOut());

        engine.setup(noLoader, new OperationOptions(false, false, false), new Cancel());
        assertTrue("same game & build must not call confirmGame", gameAsks.isEmpty());
        assertFalse(game.calls.stream().anyMatch(c -> c.startsWith("install ")));
        assertFalse(new File(ws, "ll.txt").exists());
        assertFalse(new File(ws, "needll.txt").exists());
        assertTrue(new File(ws, "compat.txt").isFile());
    }
}
