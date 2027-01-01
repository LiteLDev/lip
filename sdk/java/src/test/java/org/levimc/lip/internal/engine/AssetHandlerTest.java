package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import okhttp3.OkHttpClient;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.AdoptedContent;
import org.levimc.lip.AssetFinalizeRequest;
import org.levimc.lip.AssetHandler;
import org.levimc.lip.AssetPlanRequest;
import org.levimc.lip.AssetPlanResult;
import org.levimc.lip.Cancel;
import org.levimc.lip.Environment;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.FileWrite;
import org.levimc.lip.Host;
import org.levimc.lip.InstalledPackage;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.PackageAssetState;
import org.levimc.lip.PlannedWrite;
import org.levimc.lip.Profile;
import org.levimc.lip.UnownedScanRequest;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Tests {@link AssetHandler} two-phase transactional integration: {@code planInstall}, {@code finalizeAssets}
 * (including rollback on failure), {@code dryRun}, {@code owned=false} + {@code skipIfExists}, missing/unhandled
 * asset type -> {@code ERR_PKG_UNSUPPORTED_ASSET}, and {@code scanUnowned} during {@code Engine.adopt}.
 */
public class AssetHandlerTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private Engine openEngine(File ws, AssetHandler handler) throws LipException, IOException {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        return new Engines(new Host(new Environment("lip", "test", new File(tmp.getRoot(), "cache"), offline),
                new Profile("server", "win-x64"), null, null, null, null, null, handler, null)).of(ws);
    }

    private File makeEmbeddedPkg(String dirName, String id, String version, String entry, Object... extraFiles) throws Exception {
        File d = tmp.newFolder(dirName);
        String toml = "format = 4\nid = \"" + id + "\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n" + entry + "\n";
        Files.write(new File(d, "lip.toml").toPath(), toml.getBytes(StandardCharsets.UTF_8));
        for (int i = 0; i < extraFiles.length; i += 2) {
            File f = new File(d, (String) extraFiles[i]);
            f.getParentFile().mkdirs();
            Object v = extraFiles[i + 1];
            Files.write(f.toPath(), v instanceof byte[] ? (byte[]) v : ((String) v).getBytes(StandardCharsets.UTF_8));
        }
        return d;
    }

    @Test
    public void missingOrDecliningHandlerFailsEarlyWithUnsupportedAsset() throws Exception {
        File ws = tmp.newFolder("ws");
        File pkg = makeEmbeddedPkg("pkg-mcmod", "example.com/p/mod", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"a.txt\", dest = \"a.txt\" }] },"
                        + " { type = \"mcmod\", src = \"m.zip\" }]",
                "a.txt", "a", "m.zip", TestHttps.zip("hello.txt", "hi"));

        // 1. No AssetHandler configured
        Engine noHandler = openEngine(ws, null);
        try {
            noHandler.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
            fail("expected ERR_PKG_UNSUPPORTED_ASSET");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_UNSUPPORTED_ASSET, e.code());
        }
        assertFalse("zero file writes on early failure", new File(ws, "a.txt").exists());
        assertFalse(new File(ws, ".lip/state.json").exists());

        // 2. DryRun also fails early with ERR_PKG_UNSUPPORTED_ASSET
        try {
            noHandler.install(Collections.singletonList(pkg.getPath()), new OperationOptions(true, false, false), new Cancel());
            fail("expected ERR_PKG_UNSUPPORTED_ASSET on dryRun");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_UNSUPPORTED_ASSET, e.code());
        }

        // 3. AssetHandler present, but handles("mcmod") returns false
        AssetHandler declining = new AssetHandler() {
            @Override public boolean handles(String assetType) { return "mcpack".equals(assetType); }
            @Override public AssetPlanResult planInstall(AssetPlanRequest req, Cancel c) { throw new AssertionError(); }
            @Override public List<FileWrite> finalizeAssets(AssetFinalizeRequest req, Cancel c) { return Collections.emptyList(); }
            @Override public List<AdoptedContent> scanUnowned(UnownedScanRequest req, Cancel c) { return Collections.emptyList(); }
        };
        Engine decliningEngine = openEngine(ws, declining);
        try {
            decliningEngine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
            fail("expected ERR_PKG_UNSUPPORTED_ASSET");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_UNSUPPORTED_ASSET, e.code());
        }
        assertFalse(new File(ws, "a.txt").exists());
    }

    @Test
    public void planInstallAndFinalizeAssetsPersistAssetDataAndSkipFinalizeOnDryRun() throws Exception {
        File ws = tmp.newFolder("ws");
        File pkg = makeEmbeddedPkg("pkg-multi", "example.com/p/packs", "1.2.0",
                "deps = { \"@modpack\" = \"*\" }\n"
                        + "assets = [{ type = \"mcpack\", src = \"p1.mcpack\" }, { type = \"mcpack\", src = \"p2.mcpack\" }]",
                "p1.mcpack", TestHttps.zip("one.txt", "1"),
                "p2.mcpack", TestHttps.zip("two.txt", "2"));

        List<String> seenExistingStates = new ArrayList<>();
        AtomicInteger planCalls = new AtomicInteger();
        AtomicInteger finalizeCalls = new AtomicInteger();
        List<AssetFinalizeRequest> finalizeRequests = new ArrayList<>();

        AssetHandler handler = new AssetHandler() {
            @Override
            public boolean handles(String assetType) {
                return "mcpack".equals(assetType);
            }

            @Override
            public AssetPlanResult planInstall(AssetPlanRequest req, Cancel cancel) throws LipException {
                planCalls.incrementAndGet();
                seenExistingStates.add(req.existingState());
                List<PlannedWrite> writes = new ArrayList<>();
                for (String f : req.archive().files()) {
                    writes.add(new PlannedWrite("packs/" + req.assetHint() + "/" + f, req.archive(), f, null, true, false));
                }
                int count = req.existingState() == null ? 1
                        : JsonParser.parseString(req.existingState()).getAsJsonObject().get("count").getAsInt() + 1;
                return new AssetPlanResult(writes, "{\"count\":" + count + "}");
            }

            @Override
            public List<FileWrite> finalizeAssets(AssetFinalizeRequest req, Cancel cancel) {
                finalizeCalls.incrementAndGet();
                finalizeRequests.add(req);
                String summary = "installed=" + req.installed().size() + ",uninstalled=" + req.uninstalled().size();
                return Collections.singletonList(new FileWrite("packs/registry.json", summary.getBytes(StandardCharsets.UTF_8)));
            }

            @Override
            public List<AdoptedContent> scanUnowned(UnownedScanRequest req, Cancel cancel) {
                return Collections.emptyList();
            }
        };

        Engine engine = openEngine(ws, handler);

        // Dry run calls planInstall, skips finalizeAssets, writes nothing
        engine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(true, false, false), new Cancel());
        assertEquals(2, planCalls.get());
        assertEquals(Arrays.asList(null, "{\"count\":1}"), seenExistingStates);
        assertEquals(0, finalizeCalls.get());
        assertFalse(new File(ws, "packs/p1.mcpack/one.txt").exists());
        assertFalse(new File(ws, "packs/registry.json").exists());
        assertFalse(new File(ws, ".lip/state.json").exists());

        // Real install runs planInstall once per asset and finalizeAssets once inside transaction
        planCalls.set(0);
        seenExistingStates.clear();
        engine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertEquals(2, planCalls.get());
        assertEquals(Arrays.asList(null, "{\"count\":1}"), seenExistingStates);
        assertEquals(1, finalizeCalls.get());
        assertEquals("1", new String(Files.readAllBytes(new File(ws, "packs/p1.mcpack/one.txt").toPath()), StandardCharsets.UTF_8));
        assertEquals("2", new String(Files.readAllBytes(new File(ws, "packs/p2.mcpack/two.txt").toPath()), StandardCharsets.UTF_8));
        assertEquals("installed=1,uninstalled=0",
                new String(Files.readAllBytes(new File(ws, "packs/registry.json").toPath()), StandardCharsets.UTF_8));

        // Verify persisted asset_data in Engine.packages() and .lip/state.json
        List<InstalledPackage> pkgs = engine.packages(new Cancel());
        assertEquals(1, pkgs.size());
        assertNotNull(pkgs.get(0).assetData());
        assertEquals(JsonParser.parseString("{\"count\":2}"), JsonParser.parseString(pkgs.get(0).assetData().get("mcpack")));
        assertEquals(1, finalizeRequests.get(0).installed().size());
        assertEquals(Collections.singletonList("mcpack"), finalizeRequests.get(0).installed().get(0).assetTypes());

        // Uninstall also calls finalizeAssets with uninstalled PackageAssetState
        engine.uninstall(Collections.singletonList("example.com/p/packs"), new OperationOptions(false, false, false), new Cancel());
        assertEquals(2, finalizeCalls.get());
        assertEquals(0, finalizeRequests.get(1).installed().size());
        assertEquals(1, finalizeRequests.get(1).uninstalled().size());
        assertEquals("example.com/p/packs", finalizeRequests.get(1).uninstalled().get(0).identity());
        assertNotNull(finalizeRequests.get(1).uninstalled().get(0).assetData());
        assertEquals("installed=0,uninstalled=1",
                new String(Files.readAllBytes(new File(ws, "packs/registry.json").toPath()), StandardCharsets.UTF_8));
    }

    @Test
    public void finalizeAssetsFailureRollsBackEntireTransactionAndPreservesErrorCode() throws Exception {
        File ws = tmp.newFolder("ws");
        File pkg = makeEmbeddedPkg("pkg-rb", "example.com/p/rb", "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"self.txt\", dest = \"self.txt\" }] },"
                        + " { type = \"mcpack\", src = \"p.mcpack\" }]",
                "self.txt", "from-self",
                "p.mcpack", TestHttps.zip("p.txt", "from-pack"));

        AtomicBoolean shouldFail = new AtomicBoolean(true);
        AssetHandler handler = new AssetHandler() {
            @Override public boolean handles(String assetType) { return "mcpack".equals(assetType); }

            @Override
            public AssetPlanResult planInstall(AssetPlanRequest req, Cancel cancel) {
                return new AssetPlanResult(Collections.singletonList(
                        new PlannedWrite("packs/p.txt", req.archive(), "p.txt", null, true, false)),
                        "{\"id\":\"p\"}");
            }

            @Override
            public List<FileWrite> finalizeAssets(AssetFinalizeRequest req, Cancel cancel) throws LipException {
                if (shouldFail.get()) {
                    // REQ-WKS-001: force the failure after both kinds of assets were placed.
                    assertTrue(new File(ws, "self.txt").isFile());
                    assertTrue(new File(ws, "packs/p.txt").isFile());
                    assertTrue(new File(ws, ".lip/journal").isFile());
                    throw new LipException(ErrorCodes.ERR_JSON_PARSE, "corrupt pack list");
                }
                return Collections.emptyList();
            }

            @Override public List<AdoptedContent> scanUnowned(UnownedScanRequest req, Cancel cancel) { return Collections.emptyList(); }
        };

        Engine engine = openEngine(ws, handler);
        try {
            engine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
            fail("expected finalizeAssets failure");
        } catch (LipException e) {
            assertEquals("host error code must be preserved", ErrorCodes.ERR_JSON_PARSE, e.code());
        }

        // REQ-WKS-001: neither the files nor the transaction may survive the failure.
        assertFalse("self.txt must be rolled back", new File(ws, "self.txt").exists());
        assertFalse("packs/p.txt must be rolled back", new File(ws, "packs/p.txt").exists());
        assertFalse("state.json must not be committed", new File(ws, ".lip/state.json").exists());
        assertFalse("journal must be cleaned up after undo", engine.hasJournal(new Cancel()));
    }

    @Test
    public void unownedWriteWithSkipIfExistsSkipsExistingAndSurvivesUninstall() throws Exception {
        File ws = tmp.newFolder("ws");
        File existing = new File(ws, "worlds/w1/keep.txt");
        existing.getParentFile().mkdirs();
        Files.write(existing.toPath(), "original".getBytes(StandardCharsets.UTF_8));

        File pkg = makeEmbeddedPkg("pkg-world", "example.com/p/w", "1.0.0",
                "assets = [{ type = \"mcworld\", src = \"w.mcworld\" }]",
                "w.mcworld", TestHttps.zip("keep.txt", "overwrite", "fresh.txt", "new-file"));

        AssetHandler handler = new AssetHandler() {
            @Override public boolean handles(String assetType) { return "mcworld".equals(assetType); }

            @Override
            public AssetPlanResult planInstall(AssetPlanRequest req, Cancel cancel) {
                return new AssetPlanResult(Arrays.asList(
                        new PlannedWrite("worlds/w1/keep.txt", req.archive(), "keep.txt", null, false, true),
                        new PlannedWrite("worlds/w1/fresh.txt", null, null, "inline-bytes".getBytes(StandardCharsets.UTF_8), false, true)),
                        "{\"worlds\":[\"worlds/w1\"]}");
            }

            @Override public List<FileWrite> finalizeAssets(AssetFinalizeRequest req, Cancel cancel) { return Collections.emptyList(); }
            @Override public List<AdoptedContent> scanUnowned(UnownedScanRequest req, Cancel cancel) { return Collections.emptyList(); }
        };

        Engine engine = openEngine(ws, handler);
        engine.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());

        assertEquals("skipIfExists preserves existing file", "original",
                new String(Files.readAllBytes(existing.toPath()), StandardCharsets.UTF_8));
        assertEquals("inline content written when missing", "inline-bytes",
                new String(Files.readAllBytes(new File(ws, "worlds/w1/fresh.txt").toPath()), StandardCharsets.UTF_8));
        InstalledPackage installed = engine.packages(new Cancel()).get(0);
        assertTrue("owned=false files are not in package.files", installed.files().isEmpty());
        assertEquals("{\"worlds\":[\"worlds/w1\"]}", installed.assetData().get("mcworld"));

        // Uninstalling must NOT delete unowned files
        engine.uninstall(Collections.singletonList("example.com/p/w"), new OperationOptions(false, false, false), new Cancel());
        assertTrue(existing.isFile());
        assertTrue(new File(ws, "worlds/w1/fresh.txt").isFile());
    }

    @Test
    public void adoptDelegatesToAssetHandlerScanUnownedAndStoresLocalArchive() throws Exception {
        File ws = tmp.newFolder("ws");
        File contentDir = new File(ws, "custom/Hand");
        contentDir.mkdirs();
        Files.write(new File(contentDir, "data.bin").toPath(), "hand-bytes".getBytes(StandardCharsets.UTF_8));

        String manifestToml = "format = 4\nid = \"levimc.internal/mcmod/Hand\"\nversion = \"1.0.0\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + "assets = [{ type = \"mcmod\", src = \"Hand.mcmod\" }]\n";

        AssetHandler handler = new AssetHandler() {
            @Override public boolean handles(String assetType) { return "mcmod".equals(assetType); }
            @Override public AssetPlanResult planInstall(AssetPlanRequest req, Cancel cancel) { return new AssetPlanResult(Collections.emptyList(), null); }
            @Override public List<FileWrite> finalizeAssets(AssetFinalizeRequest req, Cancel cancel) { return Collections.emptyList(); }

            @Override
            public List<AdoptedContent> scanUnowned(UnownedScanRequest req, Cancel cancel) {
                // Skip if already installed
                for (PackageAssetState s : req.installed()) {
                    if ("levimc.internal/mcmod/Hand".equals(s.identity())) return Collections.emptyList();
                }
                return Collections.singletonList(new AdoptedContent(
                        "levimc.internal/mcmod/Hand", "1.0.0", "Hand", "mcmod", "Hand",
                        manifestToml.getBytes(StandardCharsets.UTF_8),
                        contentDir, "Hand.mcmod",
                        Collections.singletonList("custom/Hand/data.bin"),
                        Collections.singletonMap("mcmod", "{\"mod\":\"Hand\"}")));
            }
        };

        Engine engine = openEngine(ws, handler);
        assertEquals(Collections.singletonList("levimc.internal/mcmod/Hand"), engine.adopt(new Cancel()));
        assertEquals(Collections.emptyList(), engine.adopt(new Cancel()));

        List<InstalledPackage> pkgs = engine.packages(new Cancel());
        assertEquals(1, pkgs.size());
        InstalledPackage adopted = pkgs.get(0);
        assertTrue(adopted.explicit());
        assertTrue(adopted.ref(), adopted.ref().contains(".lip/local/"));
        assertEquals(Collections.singletonList("custom/Hand/data.bin"), adopted.files());
        assertEquals(JsonParser.parseString("{\"mod\":\"Hand\"}"), JsonParser.parseString(adopted.assetData().get("mcmod")));

        // Verify .lip/local/<sha256> archive exists and contains lip.toml + Hand.mcmod
        File localDir = new File(ws, ".lip/local");
        String[] stored = localDir.list();
        assertNotNull(stored);
        assertEquals(1, stored.length);
        assertTrue(stored[0].matches("[0-9a-f]{64}"));
        try (Archive a = Archive.zip(new File(localDir, stored[0]))) {
            assertTrue(a.isFile("lip.toml"));
            assertTrue(a.isFile("Hand.mcmod"));
        }

        // State JSON has asset_data and no commit
        JsonObject stateJson = JsonParser.parseString(
                new String(Files.readAllBytes(new File(ws, ".lip/state.json").toPath()), StandardCharsets.UTF_8))
                .getAsJsonObject();
        JsonObject pkgJson = stateJson.getAsJsonArray("packages").get(0).getAsJsonObject();
        assertFalse(pkgJson.has("commit"));
        assertTrue(pkgJson.has("asset_data"));
    }
}
