package org.levimc.lip.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import okhttp3.OkHttpClient;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.versions.GameVersion;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Collections;

/**
 * The engine members of lip-sdk(3) for local content and the workspace: {@code engine.readLocal}, {@code Engine.store},
 * {@code importLocalMod}, {@code releaseLocalMod}, {@code adopt()}, {@code hasJournal()} and {@code game()}.
 */
public class EngineLocalContentTest {
    private static final String PLATFORM = "android-arm64";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private final Reporter quiet = Reporter.NONE;

    private PackageEngine engine(File ws, String game) throws IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return TestGame.on(new PackageEngine(ws, new Config(tmp.newFolder(), new File(tmp.getRoot(), "cache")), offline,
                PLATFORM, null), game);
    }

    private File modFolder(String name, String version) throws Exception {
        File d = tmp.newFolder(name + "-" + version);
        Files.write(new File(d, "manifest.json").toPath(), ("{\"name\": \"" + name + "\", \"version\": \"" + version
                + "\", \"type\": \"preload-native\", \"entry\": \"lib.so\"}").getBytes(StandardCharsets.UTF_8));
        Files.write(new File(d, "lib.so").toPath(), name.getBytes(StandardCharsets.UTF_8));
        return d;
    }

    @Test
    public void readLocalAndStore() throws Exception {
        File ws = tmp.newFolder("ws");
        PackageEngine.LocalPackage p = PackageEngine.readLocal(modFolder("Hand", "1.2.3"), "client", PLATFORM);
        assertEquals("levimc.internal/mcmod/Hand", p.id);
        assertEquals("1.2.3", p.version);
        assertEquals("mcmod", p.type);
        String toml = new String(p.manifest(), StandardCharsets.UTF_8);
        assertTrue(toml, toml.contains("side = \"client\"") && toml.contains("platform = \"android-arm64\""));
        assertEquals("server", new String(PackageEngine.readLocal(modFolder("Srv", "1.0.0"), "server", "linux-x64").manifest(),
                StandardCharsets.UTF_8).replaceAll("(?s).*side = \"([a-z]+)\".*", "$1"));
        File stored = engine(ws, null).store(p);
        assertEquals(new File(ws, ".lip/local").getCanonicalFile(), stored.getParentFile().getCanonicalFile());
        assertTrue(stored.getName().matches("[0-9a-f]{64}"));
        assertEquals(stored, engine(ws, null).store(p)); // the same content, the same file

        File toml2 = tmp.newFile("x.toml");
        Files.write(toml2.toPath(), TestHttps.toml("example.com/a/b", "2.0.0", "").getBytes(StandardCharsets.UTF_8));
        PackageEngine.LocalPackage q = PackageEngine.readLocal(toml2, "client", PLATFORM);
        assertEquals(PackageEngine.LocalPackage.PACKAGE, q.type);
        assertEquals("example.com/a/b", q.id);
        assertArrayEquals(Files.readAllBytes(toml2.toPath()), q.manifest());
        assertTrue(engine(ws, null).store(q).isFile());

        try {
            PackageEngine.readLocal(new File(tmp.getRoot(), "none"), "client", PLATFORM);
            fail();
        } catch (PackageException e) {
            assertEquals("ERR_PKG_LOCAL_NOT_FOUND", e.code());
        }
        try {
            PackageEngine.readLocal(tmp.newFolder("empty"), "client", PLATFORM);
            fail();
        } catch (PackageException e) {
            assertEquals("ERR_PKG_LOCAL_NOT_A_PACKAGE", e.code());
        }
    }

    @Test
    public void importAndReleaseALocalMod() throws Exception {
        File ws = tmp.newFolder("ws");
        PackageEngine e = engine(ws, "1.21.132.01");
        assertEquals("levimc.internal/mcmod/Hand", e.importLocalMod(modFolder("Hand", "1.0.0"), new Cancel(), quiet));
        assertEquals("Hand", new String(Files.readAllBytes(new File(ws, "mods/Hand/lib.so").toPath()), StandardCharsets.UTF_8));
        PackageEngine.Installed p = e.packages().get(0);
        assertTrue(p.explicit);
        assertTrue(p.source, p.source.contains(".lip/local/"));
        // A new version replaces it.
        File v11 = modFolder("Hand", "1.1.0");
        e.importLocalMod(v11, new Cancel(), quiet);
        assertEquals("1.1.0", e.packages().get(0).version);
        // The same version again is an update, which does not fail and keeps it.
        String source = e.packages().get(0).source;
        e.importLocalMod(v11, new Cancel(), quiet);
        assertEquals(source, e.packages().get(0).source);
        assertEquals("1.1.0", e.packages().get(0).version);
        e.releaseLocalMod("levimc.internal/mcmod/Hand", new Cancel(), quiet);
        assertTrue(e.packages().isEmpty());
        assertFalse(new File(ws, "mods/Hand").exists());
        assertFalse(new File(ws, ".lip/local").exists());
        try {
            e.releaseLocalMod("levimc.internal/mcmod/Hand", new Cancel(), quiet);
            fail();
        } catch (PackageException x) {
            assertEquals(PackageException.Kind.NOT_INSTALLED, x.kind);
        }
    }

    @Test
    public void adoptWithoutArgumentsScansTheWorkspace() throws Exception {
        File ws = tmp.newFolder("ws");
        File lib = new File(ws, "mods/Hand/lib.so");
        lib.getParentFile().mkdirs();
        Files.write(lib.toPath(), "hand".getBytes(StandardCharsets.UTF_8));
        Files.write(new File(ws, "mods/Hand/manifest.json").toPath(),
                "{\"name\": \"Hand\", \"type\": \"preload-native\", \"entry\": \"lib.so\"}".getBytes(StandardCharsets.UTF_8));
        PackageEngine e = engine(ws, null);
        assertFalse(e.hasJournal());
        assertEquals(Collections.singletonList("levimc.internal/mcmod/Hand"), e.adopt(new Cancel(), quiet));
        assertEquals(Collections.emptyList(), e.adopt(new Cancel(), quiet));
        assertEquals("hand", new String(Files.readAllBytes(lib.toPath()), StandardCharsets.UTF_8));
        assertTrue(e.packages().get(0).explicit);
    }

    @Test
    public void adoptionOnAServerRecordsTheEntryOfTheServer() throws Exception {
        File ws = tmp.newFolder("srv");
        File lib = new File(ws, "mods/Hand/lib.so");
        lib.getParentFile().mkdirs();
        Files.write(lib.toPath(), "hand".getBytes(StandardCharsets.UTF_8));
        Files.write(new File(ws, "mods/Hand/manifest.json").toPath(),
                "{\"name\": \"Hand\", \"type\": \"preload-native\", \"entry\": \"lib.so\"}".getBytes(StandardCharsets.UTF_8));
        PackageEngine e = engine(ws, null).side("server");
        assertEquals(Collections.singletonList("levimc.internal/mcmod/Hand"), e.adopt(new Cancel(), quiet));
        assertEquals("server", e.state().side);
    }

    @Test
    public void theGameIsAGameVersion() throws Exception {
        File ws = tmp.newFolder("ws");
        assertNull(engine(ws, null).game());
        GameVersion g = engine(ws, "1.21.132-patch.1").game();
        assertEquals("1.21.132.1", g.build);
        assertEquals("1.21.132", g.release);
        assertEquals("1.21.132-patch.1", g.patch);
        assertEquals("", g.buildHint);
        assertFalse(engine(ws, null).hasJournal());
    }
}
