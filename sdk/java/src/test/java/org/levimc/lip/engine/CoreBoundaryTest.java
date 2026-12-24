package org.levimc.lip.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertThrows;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import okhttp3.OkHttpClient;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.packagefile.PackageFile;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/**
 * Tests {@code state.json} {@code asset_data} & legacy {@code worlds} normalization in the engine,
 * {@link Engine#releaseLocalOwner}, and {@link EngineOptions#protectedDirs}.
 */
public class CoreBoundaryTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private Engine openEngine(File ws, String side, String platform, java.util.List<String> protectedDirs)
            throws LipException, IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        Host host = new Host(null, null, null, null, null, null,
                new TestHostEnvironment(tmp.newFolder(), new File(tmp.getRoot(), "cache"), offline));
        return EngineFactory.open(ws, new EngineOptions(side, platform, null, false, protectedDirs), host);
    }

    private File localPkg(String dir, String id, String version, String extra, String... files) throws Exception {
        File d = tmp.newFolder(dir);
        String toml = "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n" + extra + "\n";
        Files.write(new File(d, "lip.toml").toPath(), toml.getBytes(StandardCharsets.UTF_8));
        for (int i = 0; i < files.length; i += 2) {
            File f = new File(d, files[i]);
            f.getParentFile().mkdirs();
            Files.write(f.toPath(), files[i + 1].getBytes(StandardCharsets.UTF_8));
        }
        return d;
    }

    @Test
    public void updatePublishesStateOnlyByReplacingThePreviousFile() throws Exception {
        File ws = tmp.newFolder("ws");
        String asset = "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"a.txt\" }] }]";
        File first = localPkg("first", "example.com/p/a", "1.0.0", asset, "a.txt", "old");
        File next = localPkg("next", "example.com/p/a", "2.0.0", asset, "a.txt", "new");
        OperationOptions options = new OperationOptions(false, false, false);
        Path state = ws.toPath().resolve(PackageFile.STATE_FILE_NAME);
        Path staged = state.resolveSibling("state.json.tmp");
        try (Engine engine = openEngine(ws, "server", "win-x64", null)) {
            engine.install(List.of(first.getPath()), options, new Cancel());
            byte[] before = Files.readAllBytes(state);

            // REQ-WKS-001, INV-WKS-001: block staging after placement; the old state and asset must survive.
            Files.createDirectory(staged);
            LipException failure = assertThrows(LipException.class,
                    () -> engine.update(List.of(next.getPath()), options, new Cancel()));
            assertEquals(ErrorCodes.ERR_PKG_OPERATION_FAILED, failure.code());
            assertArrayEquals(before, Files.readAllBytes(state));
            assertEquals("old", Files.readString(ws.toPath().resolve("a.txt")));
            assertFalse(engine.hasJournal(new Cancel()));
            Files.deleteIfExists(staged);

            // INV-WKS-001: pin the old file via a hard link so an in-place write is observable on both
            // POSIX and Windows (an open InputStream on Windows blocks atomic rename).
            Path snapshot = state.resolveSibling("old-state.json");
            Files.createLink(snapshot, state);
            engine.update(List.of(next.getPath()), options, new Cancel());
            assertArrayEquals(before, Files.readAllBytes(snapshot));
            Files.deleteIfExists(snapshot);
            assertEquals("2.0.0", PackageFile.readState(ws).packages().get(0).manifest().version());
            assertEquals("new", Files.readString(ws.toPath().resolve("a.txt")));
            assertFalse(Files.exists(staged));
        }
    }

    @Test
    public void enginePreservesAssetDataAndNormalizesLegacyWorldsWithoutWritingTopLevelWorlds() throws Exception {
        File ws = tmp.newFolder("ws");
        File lip = new File(ws, ".lip");
        lip.mkdirs();
        String legacyState = """
                {
                  "format": 4,
                  "side": "server",
                  "platform": "win-x64",
                  "packages": [
                    {
                      "manifest": {
                        "format": 4,
                        "id": "example.com/p/legacy",
                        "version": "1.0.0",
                        "variants": {"": [{"side": "server", "platform": "win-x64"}]}
                      },
                      "variant": "",
                      "explicit": true,
                      "ref": "file:///nonexistent",
                      "files": ["keep.txt"],
                      "worlds": ["worlds/old"]
                    },
                    {
                      "manifest": {
                        "format": 4,
                        "id": "example.com/p/modern",
                        "version": "1.0.0",
                        "variants": {"": [{"side": "server", "platform": "win-x64"}]}
                      },
                      "variant": "",
                      "explicit": true,
                      "ref": "file:///nonexistent2",
                      "files": ["modern.txt"],
                      "asset_data": {"mcpack": {"uuid": "1111"}}
                    }
                  ]
                }
                """;
        Files.write(new File(lip, "state.json").toPath(), legacyState.getBytes(StandardCharsets.UTF_8));

        Engine engine = openEngine(ws, "server", "win-x64", null);
        // Reading normalizes legacy worlds -> asset_data["mcworld"]
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/old\"]}"),
                JsonParser.parseString(engine.packages(new Cancel()).get(0).assetData().get("mcworld")));

        // Installing another package rewrites state.json: preserves untouched asset_data & emits no top-level worlds
        File another = localPkg("another", "example.com/p/another", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"a.txt\" }] }]", "a.txt", "a");
        engine.install(Collections.singletonList(another.getPath()), new OperationOptions(false, false, false), new Cancel());

        JsonObject after = JsonParser.parseString(
                new String(Files.readAllBytes(new File(lip, "state.json").toPath()), StandardCharsets.UTF_8))
                .getAsJsonObject();
        java.util.Map<String, JsonObject> byId = new java.util.HashMap<>();
        for (com.google.gson.JsonElement el : after.getAsJsonArray("packages")) {
            JsonObject obj = el.getAsJsonObject();
            byId.put(obj.getAsJsonObject("manifest").get("id").getAsString(), obj);
        }
        JsonObject pLegacy = byId.get("example.com/p/legacy");
        JsonObject pModern = byId.get("example.com/p/modern");
        assertNotNull(pLegacy);
        assertNotNull(pModern);
        assertFalse("top-level worlds must never be written", pLegacy.has("worlds"));
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/old\"]}"), pLegacy.getAsJsonObject("asset_data").get("mcworld"));
        assertEquals(JsonParser.parseString("{\"uuid\":\"1111\"}"), pModern.getAsJsonObject("asset_data").get("mcpack"));
    }

    @Test
    public void releaseLocalOwnerDetachesDroppableOwnerAndProtectsOthers() throws Exception {
        File ws = tmp.newFolder("ws");
        Engine engine = openEngine(ws, "server", "win-x64", null);

        // Invalid prefixes return false without touching workspace
        for (String bad : Arrays.asList("", null, "/abs", "../escape", "a/../b", "a\\b", "a\0b", ".lip", ".lip/local", ".", "./")) {
            assertFalse("must reject " + bad, engine.releaseLocalOwner(bad, new Cancel()));
        }
        assertFalse(new File(ws, ".lip/state.json").exists());

        // No state file -> returns true and writes nothing
        assertTrue(engine.releaseLocalOwner("mods/Missing/", new Cancel()));
        assertFalse(new File(ws, ".lip/state.json").exists());

        // Install a droppable local package stored in .lip/local
        File srcDir = localPkg("droppable", "levimc.internal/custom/drop", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"f.txt\", dest = \"mods/Drop/f.txt\" }] }]",
                "f.txt", "keep-me");
        LocalPackage lp = engine.readLocal(srcDir, new Cancel());
        File stored = engine.store(lp, new Cancel());
        engine.install(Collections.singletonList(stored.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertTrue(stored.isFile());
        assertTrue(new File(ws, "mods/Drop/f.txt").isFile());

        // Wrong side/platform engine returns false
        Engine wrongPlatform = openEngine(ws, "server", "linux-x64", null);
        assertFalse(wrongPlatform.releaseLocalOwner("mods/Drop/", new Cancel()));
        assertEquals(1, engine.packages(new Cancel()).size());

        // Releasing unowned prefix returns true without removing Drop
        assertTrue(engine.releaseLocalOwner("mods/Other/", new Cancel()));
        assertEquals(1, engine.packages(new Cancel()).size());

        // Releasing mods/Drop/ detaches state record, prunes .lip/local, leaves workspace file intact!
        assertTrue(engine.releaseLocalOwner("mods/Drop/", new Cancel()));
        assertTrue(engine.packages(new Cancel()).isEmpty());
        assertTrue("workspace file must remain untouched", new File(ws, "mods/Drop/f.txt").isFile());
        assertFalse("unreferenced .lip/local entry must be pruned", stored.exists());

        // Package owning files outside prefix -> cannot be dropped
        File spanning = localPkg("spanning", "example.com/p/span", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"mods/Span/a.txt\" },"
                        + " { src = \"b.txt\", dest = \"other/b.txt\" }] }]",
                "a.txt", "a", "b.txt", "b");
        engine.install(Collections.singletonList(spanning.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertFalse(engine.releaseLocalOwner("mods/Span/", new Cancel()));
        assertEquals(1, engine.packages(new Cancel()).size());

        // Package with preserve/purge/hooks -> cannot be dropped
        File withPreserve = localPkg("with-preserve", "example.com/p/pres", "1.0.0",
                "preserve = [\"mods/Pres/cfg.json\"]\n"
                        + "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"mods/Pres/a.txt\" }] }]",
                "a.txt", "a");
        engine.install(Collections.singletonList(withPreserve.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertFalse(engine.releaseLocalOwner("mods/Pres/", new Cancel()));

        // Package needed by another package -> cannot be dropped
        File needed = localPkg("needed", "levimc.internal/custom/needed", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"n.txt\", dest = \"mods/Needed/n.txt\" }] }]",
                "n.txt", "n");
        File consumer = localPkg("consumer", "example.com/p/consumer", "1.0.0",
                "deps = { \"levimc.internal/custom/needed\" = \"1.0.0\" }");
        engine.install(Collections.singletonList(needed.getPath()), new OperationOptions(false, false, false), new Cancel());
        engine.install(Collections.singletonList(consumer.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertFalse(engine.releaseLocalOwner("mods/Needed/", new Cancel()));
    }

    @Test
    public void protectedDirsAreNeverDeletedByPurgeOrEmptyCleanup() throws Exception {
        File ws = tmp.newFolder("ws");
        Engine engine = openEngine(ws, "server", "win-x64", Arrays.asList("protected_root/", "nested/keep"));

        File pkg = localPkg("prot-pkg", "example.com/p/prot", "1.0.0",
                "purge = [\"protected_root/\", \"unprotected_root/\", \"nested/keep/\"]\n"
                        + "assets = [{ type = \"self\", place = ["
                        + "{ src = \"a.txt\", dest = \"protected_root/sub/a.txt\" },"
                        + "{ src = \"b.txt\", dest = \"unprotected_root/sub/b.txt\" },"
                        + "{ src = \"c.txt\", dest = \"nested/keep/sub/c.txt\" }"
                        + "] }]",
                "a.txt", "a", "b.txt", "b", "c.txt", "c");

        engine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
        // Add an extra unowned file inside protected_root/ to verify purge of "protected_root/" doesn't match below it either
        File extraInProtected = new File(ws, "protected_root/user.txt");
        Files.write(extraInProtected.toPath(), "keep".getBytes(StandardCharsets.UTF_8));

        engine.uninstall(Collections.singletonList("example.com/p/prot"), new OperationOptions(false, false, false), new Cancel());

        assertFalse("owned file removed", new File(ws, "protected_root/sub/a.txt").exists());
        assertFalse("empty child dir inside protected root removed", new File(ws, "protected_root/sub").exists());
        assertTrue("protected_root itself must stay", new File(ws, "protected_root").isDirectory());
        assertTrue("unowned file inside protected_root must not be purged by protected_root/", extraInProtected.isFile());
        assertTrue("nested/keep must stay even when empty", new File(ws, "nested/keep").isDirectory());
        assertFalse("nested/keep/sub removed", new File(ws, "nested/keep/sub").exists());
        assertFalse("unprotected_root must be removed", new File(ws, "unprotected_root").exists());
    }
}
