package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.SourceChecks;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicInteger;

import okhttp3.OkHttpClient;

/** The game dependency github.com/LiteLDev/minecraft: virtual, never fetched, satisfied by the instance's game version. */
public class GameDependencyTest {
    private static final String PLATFORM = "android-arm64";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private final AtomicInteger requests = new AtomicInteger();
    private final Reporter quiet = HostInternals.NOOP_REPORTER;

    /** A local package directory with lip.toml and a file; returns its path. */
    private String pkg(String dir, String toml) throws IOException {
        File d = tmp.newFolder(dir);
        Files.write(new File(d, "lip.toml").toPath(), toml.getBytes(StandardCharsets.UTF_8));
        Files.write(new File(d, "readme.txt").toPath(), dir.getBytes(StandardCharsets.UTF_8));
        return d.getPath();
    }

    /** An engine of an instance of gameVersion whose every network request fails (and is counted). */
    private Engine engine(File ws, String gameVersion) throws IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            // The lists of game builds (levimc.org/api/v5/mc/) may be read; nothing else may.
            if (!chain.request().url().toString().contains("/api/v5/mc/")) requests.incrementAndGet();
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return TestGame.on(new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")), offline, PLATFORM, null), gameVersion);
    }

    private static String modpack(String id, String clientDeps) {
        return "format = 4\nid = \"" + id + "\"\nversion = \"1.0.0\"\n"
                + "\n[[variants.\"\"]]\nside = \"client\"\nplatform = \"" + PLATFORM + "\"\n"
                + "assets = [{ type = \"self\", place = [{ src = \"readme.txt\", dest = \"" + id.replace('/', '_') + ".txt\" }] }]\n"
                + "\n[variants.\"\".deps]\n\"@modpack\" = \"*\"\n" + clientDeps;
    }

    @Test
    public void gameVersionsAsSemVer() {
        // The game dependency is the client game (ClientGame): its version a.b.c is the first of ClientGame.versions.
        assertEquals("1.21.132", SourceChecks.clientGameVersions("1.21.132.01").get(0));
        assertEquals("1.21.132", SourceChecks.clientGameVersions("1.21.132").get(0));
        assertEquals("1.26.0", SourceChecks.clientGameVersions("v1.26.00.5").get(0));
        assertEquals("26.10.2", SourceChecks.clientGameVersions(" 26.10.2.1 ").get(0));
        assertTrue(SourceChecks.clientGameVersions("1.21").isEmpty());
        assertTrue(SourceChecks.clientGameVersions("").isEmpty());
        assertTrue(SourceChecks.clientGameVersions(null).isEmpty());
        assertTrue(SourceChecks.clientGameVersions("1.21.x").isEmpty());
        assertTrue(SourceChecks.clientGameVersions("1.21.132-beta").isEmpty());
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.01", "1.21.132"));
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.1", ">=1.21.130 <1.22.0"));
        assertFalse(SourceChecks.clientGameSatisfies("1.21.131.1", "1.21.132"));
        assertFalse(SourceChecks.clientGameSatisfies(null, "1.21.132"));
        assertFalse(SourceChecks.clientGameSatisfies("1.21.132.1", "not a range"));
        assertTrue(SourceChecks.isGameDependencyKey("GitHub.com/liteldev/MINECRAFT"));
        assertTrue(SourceChecks.isGameDependencyKey("github.com/LiteLDev/minecraft#x"));
        assertTrue(SourceChecks.isGameDependencyKey("github.com/LiteLDev/bds")); // its legacy alias
        assertEquals("github.com/LiteLDev/minecraft#linux", SourceChecks.canonicalGameDependency("github.com/LiteLDev/BDS#linux"));
        assertFalse(SourceChecks.isGameDependencyKey("github.com/LiteLDev/minecraft-x"));
    }

    @Test
    public void satisfiedByTheGameVersionWithoutFetching() throws Exception {
        String pack = pkg("pack", modpack("example.com/pack", "\"github.com/LiteLDev/minecraft\" = \">=1.21.130\"\n"));
        File ws = tmp.newFolder("ws");
        engine(ws, "1.21.132.01").reporter(quiet).install(Collections.singletonList(pack), new OperationOptions(false, false, false), new Cancel());
        assertTrue(new File(ws, "example.com_pack.txt").isFile());
        List<InstalledRecord> installed = engine(ws, "1.21.132.01").state().packages();
        assertEquals(1, installed.size()); // the game dependency is no package of the state
        assertEquals(0, requests.get());

        // Uninstalling re-solves the workspace with the game dependency again, offline.
        engine(ws, "1.21.132.01").reporter(quiet).uninstall(Collections.singletonList("example.com/pack"), new OperationOptions(false, false, false), new Cancel());
        assertFalse(new File(ws, "example.com_pack.txt").exists());
        assertEquals(0, requests.get());
    }

    @Test
    public void anotherGameVersionFailsClearly() throws Exception {
        String pack = pkg("pack", modpack("example.com/pack", "\"github.com/LiteLDev/minecraft\" = \"1.21.132\"\n"));
        File ws = tmp.newFolder("ws");
        try {
            engine(ws, "1.21.131.1").reporter(quiet).install(Collections.singletonList(pack), new OperationOptions(false, false, false), new Cancel());
            fail("installed on 1.21.131");
        } catch (PackageException e) {
            // The host is asked for the game 1.21.132 before anything changes, and cannot install it.
            assertEquals(PackageException.Kind.GAME_VERSION_UNSUPPORTED, e.kind); // unattended: no game is installed
            assertTrue(e.getMessage(), e.getMessage().contains("The game 1.21.132"));
        }
        assertFalse(new File(ws, "example.com_pack.txt").exists());
        assertEquals(0, requests.get());
    }

    @Test
    public void isNoPackageToInstall() throws Exception {
        File ws = tmp.newFolder("ws");
        try {
            engine(ws, null).reporter(quiet).install(Collections.singletonList("github.com/LiteLDev/minecraft"), new OperationOptions(false, false, false), new Cancel());
            fail("installed the game without a host game");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NO_PACKAGE_FOUND, e.kind);
        }
        // With a host game, the game is a request that the game of the workspace satisfies: nothing to do.
        assertTrue(engine(ws, "1.21.132.1").reporter(quiet).installWithPlan(Collections.singletonList("github.com/LiteLDev/minecraft"),
                new OperationOptions(false, false, false), new Cancel()).isEmpty());
        String variant = pkg("variant", modpack("example.com/variant", "\"github.com/LiteLDev/minecraft#x\" = \"*\"\n"));
        try {
            engine(ws, "1.21.132.1").reporter(quiet).install(Collections.singletonList(variant), new OperationOptions(false, false, false), new Cancel());
            fail("installed a variant of the game");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.NO_PACKAGE_FOUND, e.kind); // minecraft#<anything> is no valid key
            assertTrue(e.getMessage(), e.getMessage().contains("has the variants \"windows\" and \"linux\" only"));
        }
        assertEquals(0, requests.get());
    }

    @Test
    public void dualPackageUsesItsClientEntryOnly() throws Exception {
        // A server entry (bds, LeviLamina) and a client entry (minecraft): the launcher selects the client entry.
        String toml = "format = 4\nid = \"example.com/dual\"\nversion = \"1.0.0\"\n"
                + "\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"" + PLATFORM + "\"\n"
                + "assets = [{ type = \"self\", place = [{ src = \"readme.txt\", dest = \"server.txt\" }] }]\n"
                + "\n[variants.\"\".deps]\n\"@modpack\" = \"*\"\n\"github.com/LiteLDev/bds\" = \"1.21.130\"\n"
                + "\"github.com/LiteLDev/LeviLamina\" = \"1.7.0\"\n"
                + "\n[[variants.\"\"]]\nside = \"client\"\nplatform = \"" + PLATFORM + "\"\n"
                + "assets = [{ type = \"self\", place = [{ src = \"readme.txt\", dest = \"client.txt\" }] }]\n"
                + "\n[variants.\"\".deps]\n\"@modpack\" = \"*\"\n\"github.com/LiteLDev/minecraft\" = \"1.21.132\"\n";
        String dual = pkg("dual", toml);
        Engine.PackageInfo info = Engine.readPackage(new File(dual), PLATFORM);
        assertTrue(info.hasEntry());
        assertTrue(info.modpack());
        Map<String, String> expected = new LinkedHashMap<>();
        expected.put("github.com/LiteLDev/minecraft", "1.21.132");
        assertEquals(expected, info.deps());

        File ws = tmp.newFolder("ws");
        engine(ws, "1.21.132.1").reporter(quiet).install(Collections.singletonList(dual), new OperationOptions(false, false, false), new Cancel());
        assertTrue(new File(ws, "client.txt").isFile());
        assertFalse(new File(ws, "server.txt").exists());
        assertEquals(0, requests.get()); // neither bds nor LeviLamina of the server entry
    }
}
