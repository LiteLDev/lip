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
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.ArchiveReader;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.Progress;
import org.levimc.lip.host.ProvidedPackage;
import org.levimc.lip.host.ProvidedVersion;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.host.SourceProvider;
import org.levimc.lip.host.SourceQuery;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.versions.GameVersion;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/**
 * The engine members of lip-sdk(3) for local content and the workspace: {@code Engine.readLocal}, {@code Engine.store},
 * {@code Engine.releaseLocalOwner}, {@code adopt()}, {@code hasJournal()} and {@code game()}; and {@code EngineFactory.open}.
 */
public class EngineLocalContentTest {
    private static final String PLATFORM = "android-arm64";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private final Reporter quiet = HostInternals.NOOP_REPORTER;

    private Engine engine(File ws, String game) throws IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return TestGame.on(new Engine(ws, new Config(tmp.newFolder(), new File(tmp.getRoot(), "cache")), offline,
                PLATFORM, null), game);
    }

    @Test
    public void openTakesTheHost() throws Exception {
        File cache = tmp.newFolder("host-cache");
        Files.write(new File(cache, "blob").toPath(), new byte[7]);
        List<Progress> progress = Collections.synchronizedList(new ArrayList<>());
        Reporter recording = new Reporter() {
            @Override public void info(String message) { }
            @Override public void success(String message) { }
            @Override public void warning(String message) { }
            @Override public void error(String message) { }
            @Override public void progress(Progress p) { progress.add(p); }
        };
        Host host = new Host(null, null, recording, null,
                new TestHostEnvironment(tmp.newFolder("host-config"), cache, new OkHttpClient()));
        Engine e = EngineFactory.open(tmp.newFolder("ws"), new EngineOptions("server", "linux-x64", null, false), host);
        assertEquals("server", e.side());
        assertEquals(7, e.cacheSize(new Cancel()));
        e.cacheClean(new Cancel());
        assertFalse(progress.isEmpty());
        assertTrue(progress.get(progress.size() - 1).done());
        assertEquals(0, e.cacheSize(new Cancel()));
        try {
            EngineFactory.open(tmp.newFolder("ws2"), new EngineOptions("client", "", null, false), host);
            fail("no platform");
        } catch (LipException expected) {
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, expected.code());
        }
    }

    @Test
    public void readLocalAndStoreNativeAndDelegated() throws Exception {
        File ws = tmp.newFolder("ws");
        Engine e = engine(ws, null);

        // Native .toml file
        File toml2 = tmp.newFile("x.toml");
        Files.write(toml2.toPath(), TestHttps.toml("example.com/a/b", "2.0.0", "").getBytes(StandardCharsets.UTF_8));
        LocalPackage q = e.readLocal(toml2, new Cancel());
        assertEquals(LocalPackage.PACKAGE, q.type());
        assertEquals("example.com/a/b", q.id());
        assertArrayEquals(Files.readAllBytes(toml2.toPath()), q.manifest());
        File storedToml = e.store(q, new Cancel());
        assertEquals(new File(ws, ".lip/local").getCanonicalFile(), storedToml.getParentFile().getCanonicalFile());
        assertTrue(storedToml.getName().matches("[0-9a-f]{64}"));
        assertEquals(storedToml, e.store(q, new Cancel()));

        // Native directory with lip.toml
        File pkgDir = tmp.newFolder("pkg-dir");
        Files.write(new File(pkgDir, "lip.toml").toPath(),
                TestHttps.toml("example.com/a/dir", "1.0.0",
                        "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"a.txt\" }] }]")
                        .getBytes(StandardCharsets.UTF_8));
        Files.write(new File(pkgDir, "a.txt").toPath(), "hello".getBytes(StandardCharsets.UTF_8));
        LocalPackage d = e.readLocal(pkgDir, new Cancel());
        assertEquals("example.com/a/dir", d.id());
        assertTrue(e.store(d, new Cancel()).isFile());

        // Missing file -> ERR_PKG_LOCAL_NOT_FOUND
        try {
            e.readLocal(new File(tmp.getRoot(), "none"), new Cancel());
            fail();
        } catch (LipException ex) {
            assertEquals(ErrorCodes.ERR_PKG_LOCAL_NOT_FOUND, ex.code());
        }

        // Unrecognized file without SourceProvider -> ERR_PKG_LOCAL_NOT_A_PACKAGE
        File empty = tmp.newFolder("empty");
        try {
            e.readLocal(empty, new Cancel());
            fail();
        } catch (LipException ex) {
            assertEquals(ErrorCodes.ERR_PKG_LOCAL_NOT_A_PACKAGE, ex.code());
        }

        // Unrecognized file delegated to SourceProvider.readLocal
        byte[] synthToml = TestHttps.toml("levimc.internal/custom/Hand", "1.2.3",
                "assets = [{ type = \"self\", place = [{ src = \"data.bin\", dest = \"custom/data.bin\" }] }]")
                .getBytes(StandardCharsets.UTF_8);
        SourceProvider sp = new SourceProvider() {
            @Override public boolean handlesLocation(String location) { return false; }
            @Override public List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) { return Collections.emptyList(); }
            @Override public ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) { return null; }
            @Override public ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) {
                if (!path.equals(empty.getAbsoluteFile())) return null;
                ArchiveReader ar = new ArchiveReader() {
                    @Override public List<String> files() { return Collections.singletonList("data.bin"); }
                    @Override public byte[] open(String file, Cancel c) { return "payload".getBytes(StandardCharsets.UTF_8); }
                    @Override public void close() { }
                };
                return new ProvidedPackage(synthToml, ar, true, "custom", "Hand");
            }
        };
        Engine delegated = engine(ws, null).sourceProvider(sp);
        LocalPackage lp = delegated.readLocal(empty, new Cancel());
        assertEquals("levimc.internal/custom/Hand", lp.id());
        assertEquals("1.2.3", lp.version());
        assertEquals("Hand", lp.name());
        assertEquals("custom", lp.type());
        File stored = delegated.store(lp, new Cancel());
        assertTrue(stored.isFile());
        assertEquals(stored, delegated.store(lp, new Cancel()));
    }

    @Test
    public void adoptWithoutAssetHandlerReturnsEmpty() throws Exception {
        File ws = tmp.newFolder("ws");
        Engine e = engine(ws, null);
        assertFalse(e.hasJournal(new Cancel()));
        assertEquals(Collections.emptyList(), e.reporter(quiet).adopt(new Cancel()));
    }

    @Test
    public void theGameIsAGameVersion() throws Exception {
        File ws = tmp.newFolder("ws");
        assertNull(engine(ws, null).game(new Cancel()));
        GameVersion g = engine(ws, "1.21.132-patch.1").game(new Cancel());
        assertEquals("1.21.132.1", g.build());
        assertEquals("1.21.132", g.release());
        assertEquals("1.21.132-patch.1", g.patch());
        assertEquals("", g.buildHint());
        assertFalse(engine(ws, null).hasJournal(new Cancel()));
    }
}
