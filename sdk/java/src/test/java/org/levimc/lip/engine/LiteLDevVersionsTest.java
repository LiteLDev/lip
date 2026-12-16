package org.levimc.lip.engine;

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
import org.levimc.lip.host.Reporter;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/**
 * Dependency kinds and version lists (lip-package(7), "Dependency kinds"): minecraft and its alias bds are satisfied by
 * the host's game and never fetched; a short key is a LiteLDev id, whose versions come from levimc.org only.
 */
public class LiteLDevVersionsTest {
    private static final String LL = "github.com/LiteLDev/LeviLamina";
    private static final String CATALOG = "levimc.org/api/v5/mods/" + LL + "/index.json";
    private static final String CLIENTS = "levimc.org/api/v5/mc/android/versions/index.json";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private TestGame game;
    private PackageEngine engine;
    private final List<String> log = Collections.synchronizedList(new ArrayList<>());
    private final Reporter reporter = TestReporter.to(log);

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        game = TestGame.installable(null);
        engine = new PackageEngine(ws, new Config(tmp.newFolder("config"), new File(tmp.getRoot(), "cache")), server.client,
                "android-arm64", null).gameProvider(game);
        server.files.put(CLIENTS, ("{\"arm64-v8a\": [{\"version\": \"1.22.0.20\", \"beta\": true},"
                + " {\"version\": \"1.21.132.1\"}, {\"version\": \"1.21.120.4\"}]}").getBytes(StandardCharsets.UTF_8));
        String entry = "{\"side\": \"client\", \"platform\": \"android-arm64\", \"deps\": {}}";
        server.files.put(CATALOG, ("{\"id\": \"" + LL + "\", \"versions\": ["
                + "{\"version\": \"2.0.0\", \"variants\": {\"\": [" + entry + "]}},"
                + "{\"version\": \"1.2.0\", \"variants\": {\"\": [" + entry + "]}},"
                + "{\"version\": \"1.1.0\", \"variants\": {\"\": [" + entry + "]}}]}").getBytes(StandardCharsets.UTF_8));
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

    private void dryRun(String gameKey) throws Exception {
        PackageEngine.Plan plan = engine.install(Collections.singletonList(dependent(gameKey)),
                new PackageEngine.Options().dryRun(true), new Cancel(), reporter);
        assertEquals("1.21.132-patch.1", plan.game);
        assertEquals(gameKey.endsWith("#linux") ? "linux" : "", plan.gameBuildHint);
        List<String> installs = new ArrayList<>();
        for (PackageEngine.Installed p : plan.install) installs.add(p.identity + " " + p.version);
        assertEquals(java.util.Arrays.asList(LL + " 1.2.0", "example.com/p/mod 1.0.0"), installs);
        assertEquals(Collections.singletonList("installed"), game.calls); // asked, never told to install
        assertTrue(server.requests.toString(), server.requests.contains("GET " + CATALOG));
        for (String name : new String[] {"minecraft", "bds", "LeviLamina"}) assertFalse(server.requests.toString(), touched(name));
        assertFalse(new File(ws, ".lip/state.json").exists());
        assertFalse(new File(ws, "m.txt").exists());
    }

    @Test
    public void dryRunWithMinecraftReadsVersionsFromTheCatalogueOnly() throws Exception {
        dryRun("minecraft");
    }

    @Test
    public void dryRunWithBdsIsTheSame() throws Exception {
        dryRun("bds");
    }

    @Test
    public void bdsVariantIsABuildHint() throws Exception {
        dryRun("bds#linux");
    }

    @Test
    public void installAsksTheHostForTheGameAndFetchesTheArchiveByItsTag() throws Exception {
        game.installs = "1.21.132.1";
        String commit = server.commit(LL, "v1.2.0", "lip.toml", TestHttps.toml(LL, "1.2.0",
                "assets = [{ type = \"self\", place = [{ src = \"ll.txt\", dest = \"ll.txt\" }] }]"), "ll.txt", "ll");
        engine.install(Collections.singletonList(dependent("minecraft")), new PackageEngine.Options(), new Cancel(), reporter);
        assertEquals(java.util.Arrays.asList("installed", "install 1.21.132-patch.1 "), game.calls);
        assertEquals("1.21.132.1", game.game);
        assertTrue(new File(ws, "ll.txt").isFile());
        assertTrue(new File(ws, "m.txt").isFile());
        PackageEngine.Installed ll = engine.state().packages.get(0);
        assertEquals(LL, ll.identity);
        assertEquals(commit, ll.commit);
        assertFalse(touched("minecraft"));
        assertFalse(touched("bds"));
        // Installed now: listed explicitly and implicitly.
        PackageEngine.PackageList list = engine.list();
        assertEquals(Collections.singletonList("example.com/p/mod"), list.explicit);
        assertEquals(Collections.singletonList(LL), list.implicit);
        // The game is satisfied now: nothing is asked of the host but what it has.
        game.calls.clear();
        PackageEngine.Plan again = engine.update(Collections.<String>emptyList(), new PackageEngine.Options(), new Cancel(), reporter);
        assertTrue(again.install + " " + again.uninstall + " " + again.game + " " + again.markExplicit + again.unmarkExplicit, again.isEmpty());
        assertEquals(Collections.singletonList("installed"), game.calls);
    }

    @Test
    public void aLiteLDevIdWithoutACatalogueFileHasNoVersions() throws Exception {
        try {
            engine.install(Collections.singletonList("github.com/LiteLDev/Nothing"), new PackageEngine.Options().dryRun(true),
                    new Cancel(), reporter);
            fail("resolved an id the catalogue has no file for");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.VERSION_NOT_FOUND, e.kind);
            assertEquals("ERR_PKG_VERSION_NOT_FOUND", e.code());
        }
        assertFalse(touched("Nothing"));
    }

    @Test
    public void uninstallingTheGameAsksTheHostAfterwards() throws Exception {
        game.game = "1.21.132.1";
        PackageEngine.Plan plan = engine.uninstall(Collections.singletonList("minecraft"), new PackageEngine.Options(),
                new Cancel(), reporter);
        assertTrue(plan.gameUninstall);
        assertNull(game.game);
        assertEquals(java.util.Arrays.asList("installed", "uninstall"), game.calls);
    }

    @Test
    public void noDependenciesInstallsTheArgumentAlone() throws Exception {
        PackageEngine.Plan plan = engine.install(Collections.singletonList(dependent("minecraft")),
                new PackageEngine.Options().dryRun(true).noDependencies(true), new Cancel(), reporter);
        assertEquals(1, plan.install.size());
        assertNull(plan.game);
        assertFalse(server.requests.contains("GET " + CATALOG));
    }
}
