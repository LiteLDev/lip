package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assume.assumeTrue;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.host.HookConfirmation;
import org.levimc.lip.host.Reporter;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/**
 * A server workspace (lip-workspace(7), "The game"): the game's builds come from the list of the server builds of
 * levimc.org, bds#linux is read as minecraft#linux, LeviLamina resolves from its git tags, the host installs the game
 * after the user agreed, the state file records it with its build hint, and uninstalling keeps it.
 */
public class ServerWorkspaceTest {
    private static final String LL = "github.com/LiteLDev/LeviLamina";
    private static final String BUILDS = "levimc.org/api/v5/mc/bds/versions/index.json";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private TestGame game;
    private Engine engine;
    private final List<String> log = Collections.synchronizedList(new ArrayList<>());
    private final Reporter reporter = TestReporter.to(log);
    private final List<String> asked = new ArrayList<>();

    private static String toml(String id, String version, String entry) {
        return "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n[[variants.\"\"]]\n"
                + "side = \"server\"\nplatform = \"linux-x64\"\n" + entry + "\n";
    }

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        game = TestGame.installable(null);
        engine = new Engine(ws, new Config(tmp.newFolder("config"), new File(tmp.getRoot(), "cache")), server.client,
                "linux-x64", null).side("server").gameProvider(game).confirmer(new Confirmer() {
                    @Override
                    public boolean confirmHooks(List<HookConfirmation> hooks, Cancel cancel) {
                        return true;
                    }

                    @Override
                    public boolean confirmGame(GameVersion currentGame, GameVersion wantedGame, Cancel cancel) {
                        String current = Engine.gameVersionString(currentGame), wanted = Engine.gameVersionString(wantedGame);
                        asked.add(current + " -> " + wanted);
                        return true;
                    }
                });
        server.files.put(BUILDS, ("{\"server/win-x64\": [\"1.21.131.1\"], \"server/linux-x64\": [\"1.21.132.3\", \"1.21.120.4\"]}")
                .getBytes(StandardCharsets.UTF_8));
        for (String v : new String[] {"1.1.0", "1.2.0", "2.0.0"}) {
            server.commit(LL, "v" + v, "lip.toml", toml(LL, v, "deps = { \"@library\" = \"*\" }\n"
                    + "assets = [{ type = \"self\", place = [{ src = \"ll.txt\", dest = \"ll.txt\" }] }]"), "ll.txt", v);
        }
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    private String dependent(String gameKey) throws Exception {
        File d = tmp.newFolder("pkg-" + gameKey.replace('#', '-'));
        String toml = toml("example.com/p/mod", "1.0.0", "assets = [{ type = \"self\", place = [{ src = \"m.txt\", dest = \"m.txt\" }] }]")
                + "[variants.\"\".deps]\n\"" + gameKey + "\" = \">=1.21.130\"\nLeviLamina = \"1.*\"\n";
        Files.write(new File(d, "lip.toml").toPath(), toml.getBytes(StandardCharsets.UTF_8));
        Files.write(new File(d, "m.txt").toPath(), "m".getBytes(StandardCharsets.UTF_8));
        return d.getPath();
    }

    private boolean touched(String name) {
        for (String r : server.requests) {
            if (r.toLowerCase(Locale.ROOT).contains(("github.com/liteldev/" + name + ".git").toLowerCase(Locale.ROOT))) return true;
        }
        return false;
    }

    private String plan(String gameKey) throws Exception {
        Engine.Plan p = engine.reporter(reporter).installWithPlan(Collections.singletonList(dependent(gameKey)),
                new OperationOptions(true, false, false), new Cancel());
        List<String> installs = new ArrayList<>();
        for (InstalledPackage i : p.install()) installs.add(i.identity() + " " + i.version());
        return p.game() + " (" + p.gameBuildHint() + ") " + installs;
    }

    private String state() throws Exception {
        return new String(Files.readAllBytes(new File(ws, StateFile.PATH).toPath()), StandardCharsets.UTF_8);
    }

    @Test
    public void dryRunAsksTheHostForTheGameAndResolvesLeviLaminaFromGitTags() throws Exception {
        assertEquals("1.21.132-patch.3 () [" + LL + " 1.2.0, example.com/p/mod 1.0.0]", plan("minecraft"));
        assertEquals(Collections.singletonList("installed"), game.calls);
        assertTrue(asked.isEmpty());
        assertTrue(server.requests.toString(), server.requests.contains("GET " + BUILDS));
        assertTrue(touched("LeviLamina"));
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
        for (String r : server.requests) assertFalse(r, r.contains("levimc.org/api/v5/mods"));
        assertFalse(new File(ws, StateFile.PATH).exists());
    }

    @Test
    public void bdsLinuxGivesTheSamePlanAsMinecraftLinux() throws Exception {
        String bds = plan("bds#linux");
        assertEquals("1.21.132-patch.3 (linux) [" + LL + " 1.2.0, example.com/p/mod 1.0.0]", bds);
        assertEquals(bds, plan("minecraft#linux"));
        // Another build of the server reads the other member of the list.
        assertEquals("1.21.131-patch.1 (windows) [" + LL + " 1.2.0, example.com/p/mod 1.0.0]", plan("minecraft#windows"));
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
    }

    @Test
    public void installRecordsTheGameAndUninstallKeepsIt() throws Exception {
        engine.reporter(reporter).install(Collections.singletonList(dependent("bds#linux")), new OperationOptions(false, false, false), new Cancel());
        assertEquals(Collections.singletonList("null -> 1.21.132-patch.3"), asked);
        assertEquals(Arrays.asList("installed", "install 1.21.132-patch.3 linux"), game.calls);
        assertTrue(state(), state().contains("\"side\": \"server\""));
        assertTrue(state(), state().contains("\"build\": \"1.21.132.3\""));
        assertTrue(state(), state().contains("\"build_hint\": \"linux\""));
        assertTrue(new File(ws, "ll.txt").isFile());
        org.levimc.lip.versions.GameVersion g = engine.game(new Cancel());
        assertEquals("1.21.132.3", g.build());
        assertEquals("1.21.132", g.release());
        assertEquals("1.21.132-patch.3", g.patch());
        assertEquals("linux", g.buildHint());
        assertFalse(g.preview());

        engine.reporter(reporter).uninstall(Collections.singletonList("example.com/p/mod"), new OperationOptions(false, false, false), new Cancel());
        assertTrue(engine.state().packages().isEmpty());
        assertEquals("1.21.132-patch.3", game.game);
        assertTrue(state(), state().contains("\"build\": \"1.21.132.3\""));
        int installs = 0;
        for (String c : game.calls) if (c.startsWith("install ")) installs++;
        assertEquals(game.calls.toString(), 1, installs); // the game was neither installed again nor removed
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
    }

    @Test
    public void aClientStateIsNoServerWorkspace() throws Exception {
        Files.createDirectories(new File(ws, ".lip").toPath());
        Files.write(new File(ws, StateFile.PATH).toPath(),
                "{\"format\": 4, \"side\": \"client\", \"platform\": \"linux-x64\", \"packages\": []}".getBytes(StandardCharsets.UTF_8));
        try {
            engine.reporter(reporter).install(Collections.singletonList(dependent("minecraft")), new OperationOptions(true, false, false),
                    new Cancel());
            org.junit.Assert.fail("planned a client workspace as a server");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.ENV_MISMATCH, e.kind);
        }
    }
}
