package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import okhttp3.OkHttpClient;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.ArchiveReader;
import org.levimc.lip.Cancel;
import org.levimc.lip.Environment;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.Host;
import org.levimc.lip.InstalledPackage;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Profile;
import org.levimc.lip.ProvidedPackage;
import org.levimc.lip.ProvidedVersion;
import org.levimc.lip.SourceProvider;
import org.levimc.lip.SourceQuery;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Tests {@link SourceProvider} integration for third-party remote sources (resolution, version selection, update,
 * no {@code commit} in {@code state.json}) and local unrecognized paths ({@code localStore=true} -> {@code .lip/local}).
 */
public class SourceProviderTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private Engine openEngine(File ws, SourceProvider provider) throws LipException, IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return new Engines(new Host(new Environment("lip", "test", new File(tmp.getRoot(), "cache"), offline),
                new Profile("server", "win-x64"), null, null, null, null, null, null, provider)).of(ws);
    }

    private static ArchiveReader mapReader(Map<String, byte[]> files) {
        return new ArchiveReader() {
            @Override public List<String> files() { return new java.util.ArrayList<>(files.keySet()); }
            @Override public byte[] open(String file, Cancel cancel) throws LipException {
                byte[] b = files.get(file);
                if (b == null) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, file);
                return b;
            }
            @Override public void close() { }
        };
    }

    private static byte[] manifest(String id, String version, String destFile) {
        String toml = "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + "assets = [{ type = \"self\", place = [{ src = \"payload.txt\", dest = \"" + destFile + "\" }] }]\n";
        return toml.getBytes(StandardCharsets.UTF_8);
    }

    @Test
    public void resolvesInstallsAndUpdatesRemoteSourceProviderWithoutCommit() throws Exception {
        File ws = tmp.newFolder("ws");
        String loc = "thirdparty.example/pkg/123";
        List<ProvidedVersion> offered = new java.util.ArrayList<>(Arrays.asList(
                new ProvidedVersion("1.0.0"), new ProvidedVersion("2.0.0")));
        AtomicInteger listCalls = new AtomicInteger();

        SourceProvider provider = new SourceProvider() {
            @Override
            public boolean handlesLocation(String location) {
                return location.toLowerCase(java.util.Locale.ROOT).startsWith("thirdparty.example/");
            }

            @Override
            public List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) {
                listCalls.incrementAndGet();
                return new java.util.ArrayList<>(offered);
            }

            @Override
            public ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) {
                Map<String, byte[]> files = new LinkedHashMap<>();
                files.put("payload.txt", ("version-" + version).getBytes(StandardCharsets.UTF_8));
                return new ProvidedPackage(manifest(query.location(), version, "tp/payload.txt"),
                        mapReader(files), false, null, null);
            }

            @Override
            public ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) {
                return null;
            }
        };

        Engine engine = openEngine(ws, provider);

        // Install exact version 1.0.0
        engine.install(Collections.singletonList(loc + "@1.0.0"), new OperationOptions(false, false, false), new Cancel());
        assertEquals("version-1.0.0", new String(Files.readAllBytes(new File(ws, "tp/payload.txt").toPath()), StandardCharsets.UTF_8));
        assertTrue(listCalls.get() >= 1);

        // Verify state.json omits commit!
        JsonObject stateJson = JsonParser.parseString(
                new String(Files.readAllBytes(new File(ws, ".lip/state.json").toPath()), StandardCharsets.UTF_8))
                .getAsJsonObject();
        JsonObject pkgJson = stateJson.getAsJsonArray("packages").get(0).getAsJsonObject();
        assertFalse("SourceProvider package must omit commit in state.json", pkgJson.has("commit"));

        // Update to latest (without ref -> 2.0.0)
        engine.update(Collections.singletonList(loc), new OperationOptions(false, false, false), new Cancel());
        assertEquals("version-2.0.0", new String(Files.readAllBytes(new File(ws, "tp/payload.txt").toPath()), StandardCharsets.UTF_8));
        assertEquals("2.0.0", engine.packages(new Cancel()).get(0).version());

        // Branch/tag/rev refs are rejected for SourceProvider
        try {
            engine.install(Collections.singletonList("thirdparty.example/pkg/999@branch:main"),
                    new OperationOptions(false, false, false), new Cancel());
            fail("branch ref must be rejected for SourceProvider");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.code());
        }
    }

    @Test
    public void installUnrecognizedLocalPathDelegatesToSourceProviderAndPersistsToLocalStore() throws Exception {
        File ws = tmp.newFolder("ws");
        File rawFile = tmp.newFile("my-content.custom");
        Files.write(rawFile.toPath(), "raw-bytes".getBytes(StandardCharsets.UTF_8));

        SourceProvider provider = new SourceProvider() {
            @Override public boolean handlesLocation(String location) { return false; }
            @Override public List<ProvidedVersion> listVersions(SourceQuery query, Cancel cancel) { return Collections.emptyList(); }
            @Override public ProvidedPackage readPackage(SourceQuery query, String version, Cancel cancel) { return null; }

            @Override
            public ProvidedPackage readLocal(File path, String side, String platform, Cancel cancel) {
                if (!path.equals(rawFile.getAbsoluteFile())) return null;
                Map<String, byte[]> files = new LinkedHashMap<>();
                files.put("payload.txt", "from-local-provider".getBytes(StandardCharsets.UTF_8));
                return new ProvidedPackage(
                        manifest("levimc.internal/custom/my-content", "1.0.0", "content/data.txt"),
                        mapReader(files), true, "custom", "my-content");
            }
        };

        Engine engine = openEngine(ws, provider);

        // Dry run must NOT write to .lip/local
        engine.install(Collections.singletonList(rawFile.getPath()), new OperationOptions(true, false, false), new Cancel());
        assertFalse(new File(ws, ".lip/local").exists());
        assertFalse(new File(ws, "content/data.txt").exists());

        // Real install stores archive in .lip/local/<sha256> and records it in state.json
        engine.install(Collections.singletonList(rawFile.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertEquals("from-local-provider",
                new String(Files.readAllBytes(new File(ws, "content/data.txt").toPath()), StandardCharsets.UTF_8));
        InstalledPackage installed = engine.packages(new Cancel()).get(0);
        assertEquals("levimc.internal/custom/my-content", installed.id());
        assertTrue("ref must point to .lip/local/<sha256>", installed.ref().contains(".lip/local/"));

        File localDir = new File(ws, ".lip/local");
        assertTrue(localDir.isDirectory());
        assertEquals(1, localDir.list().length);
    }
}
