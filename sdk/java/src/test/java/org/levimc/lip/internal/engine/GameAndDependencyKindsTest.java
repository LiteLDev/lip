package org.levimc.lip.internal.engine;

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
import org.levimc.lip.Cancel;
import org.levimc.lip.Confirmer;
import org.levimc.lip.GameVersion;
import org.levimc.lip.HookConfirmation;
import org.levimc.lip.InstalledList;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.PlannedPackage;
import org.levimc.lip.Reporter;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/**
 * Dependency kinds and the game (lip-package(7), "Dependency kinds"; lip-workspace(7), "The game"): minecraft and its
 * alias bds are satisfied by the host's game and never fetched; the host installs a game, after the user agreed, before
 * the transaction, and the game is never removed; a short key is a LiteLDev id, resolved from its git version tags as
 * any other package; fake keys other than @modpack and @library are ignored.
 */
public class GameAndDependencyKindsTest {
    private static final String LL = "github.com/LiteLDev/LeviLamina";
    private static final String CLIENTS = "levimc.org/api/v5/mc/android/versions/index.json";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private TestGame game;
    private Engine engine;
    private final List<String> log = Collections.synchronizedList(new ArrayList<>());
    private final Reporter reporter = TestReporter.to(log);
    /** The questions of confirmGame, "current -> wanted". */
    private final List<String> asked = new ArrayList<>();
    private boolean agree = true;
    private String llTag;

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        game = TestGame.installable(null);
        engine = new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")), server.client,
                "android-arm64", null).gameProvider(game).confirmer(new Confirmer() {
                    @Override
                    public boolean confirmHooks(List<HookConfirmation> hooks, Cancel cancel) {
                        return true;
                    }

                    @Override
                    public boolean confirmGame(GameVersion currentGame, GameVersion wantedGame, Cancel cancel) {
                        String current = Engine.gameVersionString(currentGame), wanted = Engine.gameVersionString(wantedGame);
                        asked.add(current + " -> " + wanted);
                        return agree;
                    }
                });
        server.files.put(CLIENTS, ("{\"arm64-v8a\": [{\"version\": \"1.22.0.20\", \"beta\": true},"
                + " {\"version\": \"1.21.132.1\"}, {\"version\": \"1.21.120.4\"}]}").getBytes(StandardCharsets.UTF_8));
        for (String v : new String[] {"1.1.0", "1.2.0", "2.0.0"}) {
            String tag = server.commit(LL, "v" + v, "lip.toml", TestHttps.toml(LL, v,
                    "deps = { \"@library\" = \"*\", \"@future\" = \"anything\" }\n"
                            + "assets = [{ type = \"self\", place = [{ src = \"ll.txt\", dest = \"ll.txt\" }] }]"), "ll.txt", v);
            if (v.equals("1.2.0")) llTag = tag;
        }
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    /** A local package depending on the game written as {@code gameKey} and on the short key LeviLamina. */
    private String dependent(String gameKey) throws Exception {
        File d = tmp.newFolder("pkg-" + gameKey.replace('#', '-'));
        String toml = TestHttps.toml("example.com/p/mod", "1.0.0", "assets = [{ type = \"self\", place = [{ src = \"m.txt\", dest = \"m.txt\" }] }]")
                + "[variants.\"\".deps]\n\"" + gameKey + "\" = \">=1.21.130\"\nLeviLamina = \"1.*\"\n";
        Files.write(new File(d, "lip.toml").toPath(), toml.getBytes(StandardCharsets.UTF_8));
        Files.write(new File(d, "m.txt").toPath(), "m".getBytes(StandardCharsets.UTF_8));
        return d.getPath();
    }

    /** Whether a request went to the git repository of {@code name} of LiteLDev. */
    private boolean touched(String name) {
        for (String r : server.requests) {
            if (r.toLowerCase(Locale.ROOT).contains(("github.com/liteldev/" + name + ".git").toLowerCase(Locale.ROOT))) return true;
        }
        return false;
    }

    private boolean catalogueRead() {
        for (String r : server.requests) if (r.contains("levimc.org/api/v5/mods")) return true;
        return false;
    }

    private String read(String path) throws Exception {
        return new String(Files.readAllBytes(new File(ws, path).toPath()), StandardCharsets.UTF_8);
    }

    @Test
    public void dryRunAsksTheHostAndResolvesLeviLaminaFromItsTags() throws Exception {
        Engine.Plan plan = engine.reporter(reporter).installWithPlan(Collections.singletonList(dependent("minecraft")),
                new OperationOptions(true, false, false), new Cancel());
        assertEquals("1.21.132-patch.1", plan.game());
        assertEquals("", plan.gameBuildHint());
        List<String> installs = new ArrayList<>();
        for (InstalledRecord p : plan.install()) installs.add(p.identity() + " " + p.version());
        assertEquals(Arrays.asList(LL + " 1.2.0", "example.com/p/mod 1.0.0"), installs);
        PlannedPackage g = plan.packages().get(0);
        assertEquals("install github.com/LiteLDev/minecraft 1.21.132-patch.1", g.toString());
        assertEquals("1.21.132.1", g.game().build());
        assertEquals("1.21.132", g.game().release());
        assertEquals("1.21.132-patch.1", g.game().patch());
        assertEquals("", g.game().buildHint());
        assertEquals("install " + LL + " 1.2.0", plan.packages().get(1).toString());
        assertNull(plan.packages().get(1).game());
        assertEquals(3, plan.packages().size());
        assertEquals(Collections.singletonList("installed"), game.calls); // asked, never told to install
        assertTrue(asked.isEmpty()); // a dry run changes nothing, so it asks nothing
        assertTrue(touched("LeviLamina"));
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
        assertFalse(server.requests.toString(), catalogueRead());
        assertFalse(new File(ws, ".lip/state.json").exists());
        assertFalse(new File(ws, "m.txt").exists());
    }

    @Test
    public void bdsIsReadAsMinecraft() throws Exception {
        Engine.Plan a = engine.reporter(reporter).installWithPlan(Collections.singletonList(dependent("bds")),
                new OperationOptions(true, false, false), new Cancel());
        assertEquals("1.21.132-patch.1", a.game());
        assertEquals(2, a.install().size());
        assertFalse(touched("bds"));
        assertFalse(touched("minecraft"));
    }

    @Test
    public void aBuildOfTheServerIsNoneOfTheClientWhetherWrittenAsBdsOrMinecraft() throws Exception {
        List<String> messages = new ArrayList<>();
        for (String key : new String[] {"bds#linux", "minecraft#linux"}) {
            try {
                engine.reporter(reporter).install(Collections.singletonList(dependent(key)), new OperationOptions(true, false, false),
                        new Cancel());
                fail("a client workspace took the build linux of the game");
            } catch (PackageException e) {
                messages.add(e.kind + " " + e.getMessage());
            }
        }
        assertEquals(messages.get(0), messages.get(1));
        assertTrue(messages.get(0), messages.get(0).contains("the client has no build \"linux\""));
        assertTrue(messages.get(0), messages.get(0).contains("minecraft#linux")); // bds#linux is read as minecraft#linux
        assertFalse(touched("bds"));
        assertFalse(touched("minecraft"));
    }

    @Test
    public void installAsksTheUserThenTheHostAndNeverRemovesTheGame() throws Exception {
        game.installs = "1.21.132.1";
        engine.reporter(reporter).install(Collections.singletonList(dependent("minecraft")), new OperationOptions(false, false, false), new Cancel());
        assertEquals(Collections.singletonList("null -> 1.21.132-patch.1"), asked);
        assertEquals(Arrays.asList("installed", "install 1.21.132-patch.1 "), game.calls);
        assertTrue(new File(ws, "ll.txt").isFile());
        assertTrue(new File(ws, "m.txt").isFile());
        InstalledRecord ll = engine.state().packages().get(0);
        assertEquals(LL, ll.identity());
        assertEquals(llTag, ll.commit());
        assertTrue(read(StateFile.PATH), read(StateFile.PATH).contains("\"build\": \"1.21.132.1\""));
        InstalledList list = engine.list(new Cancel());
        assertEquals(Collections.singletonList("example.com/p/mod@1.0.0"), list.explicit());
        assertEquals(Collections.singletonList(LL + "@1.2.0"), list.implicit());

        // The game is satisfied now: nothing is asked.
        game.calls.clear();
        Engine.Plan again = engine.reporter(reporter).updateWithPlan(Collections.<String>emptyList(), new OperationOptions(false, false, false), new Cancel());
        assertTrue(again.install() + " " + again.uninstall() + " " + again.game(), again.isEmpty());
        assertEquals(Collections.singletonList("installed"), game.calls);
        assertEquals(1, asked.size());

        // Uninstalling every package leaves the game and its record.
        engine.reporter(reporter).uninstall(Collections.singletonList("example.com/p/mod"), new OperationOptions(false, false, false), new Cancel());
        assertTrue(engine.state().packages().isEmpty());
        assertEquals("1.21.132.1", game.game);
        assertTrue(read(StateFile.PATH), read(StateFile.PATH).contains("\"build\": \"1.21.132.1\""));
        assertFalse(game.calls.toString(), game.calls.toString().contains("install "));
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
    }

    @Test
    public void aDeclinedGameChangesNothing() throws Exception {
        agree = false;
        try {
            engine.reporter(reporter).install(Collections.singletonList(dependent("minecraft")), new OperationOptions(false, false, false), new Cancel());
            fail("installed without the game");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.GAME_VERSION_UNSUPPORTED, e.kind);
            assertEquals("ERR_PKG_GAME_VERSION_UNSUPPORTED", e.code());
        }
        assertEquals(Collections.singletonList("null -> 1.21.132-patch.1"), asked);
        assertEquals(Collections.singletonList("installed"), game.calls);
        assertNull(game.game);
        assertFalse(new File(ws, StateFile.PATH).exists());
        assertFalse(new File(ws, "m.txt").exists());
    }

    @Test
    public void updatingTheGameAsksForTheNewest() throws Exception {
        game.game = "1.21.120.4";
        Engine.Plan plan = engine.reporter(reporter).updateWithPlan(Collections.singletonList("minecraft"), new OperationOptions(false, false, false),
                new Cancel());
        assertEquals("1.21.132-patch.1", plan.game());
        assertEquals(Collections.singletonList("1.21.120-patch.4 -> 1.21.132-patch.1"), asked);
        assertEquals("1.21.132-patch.1", game.game);
        // The newest already: nothing to do.
        assertTrue(engine.reporter(reporter).updateWithPlan(Collections.singletonList("minecraft"), new OperationOptions(false, false, false), new Cancel()).isEmpty());
        assertEquals(1, asked.size());
        assertFalse(touched("minecraft"));
    }

    @Test
    public void theGameIsNoPackageToUninstall() throws Exception {
        game.game = "1.21.132.1";
        try {
            engine.reporter(reporter).uninstall(Collections.singletonList("minecraft"), new OperationOptions(false, false, false), new Cancel());
            fail("uninstalled the game");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NOT_INSTALLED, e.kind);
        }
        assertEquals("1.21.132.1", game.game);
    }

    @Test
    public void noDependenciesInstallsTheArgumentAlone() throws Exception {
        Engine.Plan plan = engine.reporter(reporter).installWithPlan(Collections.singletonList(dependent("minecraft")),
                new OperationOptions(true, false, true), new Cancel());
        assertEquals(1, plan.install().size());
        assertNull(plan.game());
        assertFalse(touched("LeviLamina"));
    }

    @Test
    public void theServerTakesItsBuildsFromTheListOfTheServer() throws Exception {
        server.files.put("levimc.org/api/v5/mc/bds/versions/index.json", ("{\"server/win-x64\": [\"1.21.130.4\"],"
                + " \"server/linux-x64\": [\"1.21.132.1\", \"1.21.131.2\"]}").getBytes(StandardCharsets.UTF_8));
        Http http = server.http(new File(tmp.getRoot(), "cache2"), null, new Cancel());
        assertEquals(Arrays.asList("1.21.132.1", "1.21.131.2"), Engine.gameBuilds(http, "server", "linux-x64", ""));
        assertEquals(Collections.singletonList("1.21.130.4"), Engine.gameBuilds(http, "server", "linux-x64", "windows"));
        assertEquals(Arrays.asList("1.21.132.1", "1.21.120.4"), Engine.gameBuilds(http, "client", "android-arm64", ""));
    }

    @Test
    public void anOldRecordOfBdsIsTheGame() throws Exception {
        String old = "{\"format\": 4, \"side\": \"server\", \"platform\": \"linux-x64\", \"packages\": [{\"manifest\": "
                + "{\"format\": 4, \"id\": \"github.com/LiteLDev/bds\", \"version\": \"1.21.130-patch.4\"}, \"variant\": \"linux\","
                + " \"explicit\": true, \"ref\": \"github.com/LiteLDev/bds#linux\", \"files\": [\"bedrock_server\"]}]}";
        StateFile s = StateFile.parse(old.getBytes(StandardCharsets.UTF_8));
        assertTrue(s.packages.isEmpty());
        assertEquals("1.21.130.4", s.game.build);
        assertEquals("linux", s.game.buildHint);
        assertTrue(new String(s.toJson(), StandardCharsets.UTF_8).contains("\"build_hint\": \"linux\""));
    }
}
