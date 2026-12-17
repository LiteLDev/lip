package org.levimc.lip.modpack;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.catalog.Catalog;
import org.levimc.lip.catalog.LoaderLists;
import org.levimc.lip.catalog.SetupTarget;
import org.levimc.lip.engine.BedrockLayout;
import org.levimc.lip.engine.Engine;
import org.levimc.lip.engine.EngineFactory;
import org.levimc.lip.engine.EngineOptions;
import org.levimc.lip.engine.OperationOptions;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.host.TestEnvironment;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.internal.content.ContentPackages;
import org.levimc.lip.packagefile.Dependency;
import org.levimc.lip.packagefile.Entry;
import org.levimc.lip.packagefile.PackageFile;
import org.levimc.lip.packagefile.PackageFileDocument;
import org.levimc.lip.packagefile.StateFile;
import org.levimc.lip.sources.ArchiveSource;
import org.levimc.lip.sources.Sources;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

import okhttp3.OkHttpClient;

/** Exporting an instance as a modpack (LiteLDev/LeviLauncher#311, LiteLDev/lip#513). */
public class ModpackExportTest {
    private static final String GAME = "internal/games/com.mojang";
    private static final String LL = "github.com/LiteLDev/LeviLamina";
    private static final String MC = SourceChecks.MINECRAFT;
    /** The game version of the instance, as the launcher stores it (four parts). */
    private static final String GAME_VERSION = "1.21.132.01";
    private static final String PACK_UUID = "11111111-2222-4333-8444-555555555555";
    /** The game version of the exported instance of exportedModpackImportsOnItsGame. */
    private static final String MC_VERSION = "1.26.60.05";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    /** The game of a client instance of the build {@code build}; null when it is no build. */
    private static GameVersion game(String build) {
        return Versions.parseGame(build);
    }

    private static void write(File root, String path, String content) throws Exception {
        File f = new File(root, path);
        f.getParentFile().mkdirs();
        Files.write(f.toPath(), content.getBytes(StandardCharsets.UTF_8));
    }

    private static String read(File root, String path) throws Exception {
        return new String(Files.readAllBytes(new File(root, path).toPath()), StandardCharsets.UTF_8);
    }

    /** An instance with LeviLamina, a remote mod (with config), a hand-added mod, a local package, a pack and a world. */
    private File instance(List<ModpackExport.Pkg> pkgs) throws Exception {
        File ws = tmp.newFolder("instance");
        write(ws, "mods/LeviLamina/LeviLamina.so", "ll");
        write(ws, "mods/Remote/remote.so", "r");
        write(ws, "mods/Remote/config/settings.json", "{\"a\": 1}");
        write(ws, "mods/Remote/config/sub/x.toml", "x = 1");
        write(ws, "mods/Remote/data/config.json", "not configuration");
        write(ws, "mods/Hand/hand.so", "h");
        write(ws, "mods/Hand/manifest.json", "{\"name\": \"Hand\", \"version\": \"0.3.0\"}");
        write(ws, "mods/Hand/config.toml", "y = 2");
        write(ws, "local/readme.txt", "local");
        write(ws, ".lip/state.json", "{}");
        write(ws, GAME + "/behavior_packs/mine/manifest.json", "{\"header\": {\"name\": \"My Pack\", \"uuid\": \"" + PACK_UUID
                + "\", \"version\": [1, 0, 0]}, \"modules\": [{\"type\": \"data\"}]}");
        write(ws, GAME + "/behavior_packs/mine/main.js", "js");
        write(ws, GAME + "/behavior_packs/theirs/manifest.json", "{\"header\": {\"uuid\": \"" + PACK_UUID.replace('1', '9')
                + "\", \"version\": [1, 0, 0]}, \"modules\": [{\"type\": \"data\"}]}");
        write(ws, GAME + "/minecraftWorlds/AbC=/level.dat", "level");
        write(ws, GAME + "/minecraftWorlds/AbC=/levelname.txt", "My World\n");
        write(ws, GAME + "/minecraftWorlds/AbC=/db/CURRENT", "db");
        write(ws, GAME + "/minecraftWorlds/notaworld/x.txt", "x");
        pkgs.add(new ModpackExport.Pkg(LL, "1.4.0+abc", false, true, Arrays.asList("mods/LeviLamina/LeviLamina.so"),
                Collections.emptyList()));
        pkgs.add(new ModpackExport.Pkg("github.com/a/remote", "2.0.0", true, true,
                Arrays.asList("mods/Remote/remote.so", GAME + "/behavior_packs/theirs/manifest.json"), Arrays.asList(LL)));
        pkgs.add(new ModpackExport.Pkg("github.com/a/implicit", "0.1.0", false, true, Collections.emptyList(), Collections.emptyList()));
        pkgs.add(new ModpackExport.Pkg("example.com/local", "1.0.0", true, false, Arrays.asList("local/readme.txt", "local/gone.txt"),
                Arrays.asList("github.com/a/implicit")));
        return ws;
    }

    private static ModpackItem item(ModpackPlan plan, String id) {
        for (ModpackItem it : plan.items()) if (it.id().equals(id)) return it;
        return null;
    }

    @Test
    public void plansWhatIsShared() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        ModpackPlan plan = ModpackExport.plan(ws, pkgs, "android-arm64", new File(ws, GAME), game(GAME_VERSION));
        assertEquals("1.21.132", plan.game().release());
        assertEquals("1.4.0", plan.leviLamina);
        assertEquals("dependency:" + LL, plan.dependencies().get(0).id());
        assertTrue(plan.dependencies().get(0).required());
        assertEquals("1.4.0", plan.dependencies().get(0).range());
        assertTrue(dependency(plan, "dependency:github.com/a/remote") != null);
        assertTrue(dependency(plan, "dependency:github.com/a/implicit") != null); // a dependency of a bundled package
        assertFalse(dependency(plan, "dependency:github.com/a/remote").required());
        assertNull(item(plan, "mod:Remote"));
        assertNull(item(plan, "mod:LeviLamina"));

        ModpackItem config = item(plan, "config:Remote");
        assertEquals(Arrays.asList("mods/Remote/config/settings.json", "mods/Remote/config/sub/x.toml"), config.files);
        assertEquals("dependency:github.com/a/remote", config.owner());
        ModpackItem hand = item(plan, "mod:Hand");
        assertEquals("0.3.0", hand.detail());
        assertEquals(Arrays.asList("mods/Hand/hand.so", "mods/Hand/manifest.json"), hand.files);
        assertEquals("mod:Hand", item(plan, "config:Hand").owner());
        assertEquals("content/mcmod/Hand.mcmod", hand.archivePath);
        assertEquals(Collections.singletonList("local/readme.txt"), item(plan, "file:example.com/local").files);

        ModpackItem pack = item(plan, "behaviorPack:" + PACK_UUID);
        assertEquals(Kind.BEHAVIOR_PACK, pack.kind());
        assertEquals("My Pack", pack.name());
        assertEquals("content/mcpack/" + PACK_UUID + ".mcpack", pack.archivePath);
        assertEquals(1, countKind(plan, Kind.BEHAVIOR_PACK)); // the remote one is not shared
        ModpackItem world = item(plan, "world:AbC=");
        assertEquals("My World", world.name());
        assertEquals("content/mcworld/AbC=.mcworld", world.archivePath);
        assertEquals(1, countKind(plan, Kind.WORLD));

        // Leaving out a dependency leaves out its configuration; LeviLamina cannot be left out.
        Set<String> excluded = new HashSet<>(Arrays.asList("dependency:github.com/a/remote", "dependency:" + LL));
        List<ModpackItem> chosen = plan.chosen(excluded);
        assertTrue(plan.chosenDependencies(excluded).contains(plan.dependencies().get(0)));
        assertFalse(plan.chosenDependencies(excluded).contains(dependency(plan, "dependency:github.com/a/remote")));
        assertFalse(chosen.contains(config));
    }

    private static ModpackDependency dependency(ModpackPlan plan, String id) {
        for (ModpackDependency d : plan.dependencies()) if (d.id().equals(id)) return d;
        return null;
    }

    private static int countKind(ModpackPlan plan, Kind kind) {
        int n = 0;
        for (ModpackItem it : plan.items()) if (it.kind() == kind) n++;
        return n;
    }

    @Test
    public void writesThePackageFile() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        ModpackPlan plan = ModpackExport.plan(ws, pkgs, "android-arm64", new File(ws, GAME), game(GAME_VERSION));
        String toml = new String(ModpackExport.manifest(plan, Collections.emptySet(), new ModpackMeta("modpack.local/my-pack", "1.0.0", "My {{Pack}}", ""), plan.platform), StandardCharsets.UTF_8);
        assertTrue(toml, toml.contains("side = \"client\"\nplatform = \"android-arm64\""));
        assertTrue(toml, toml.contains("\"@modpack\" = \"*\"\n\"" + MC + "\" = \"1.21.132\"\n\"" + LL + "\" = \"1.4.0\""));
        assertTrue(toml, toml.contains("\"github.com/a/remote\" = \"2.0.0\""));
        assertTrue(toml, toml.contains("type = \"mcpack\"\nsrc = \"content/mcpack/" + PACK_UUID + ".mcpack\""));
        assertTrue(toml, toml.contains("type = \"mcworld\"\nsrc = \"content/mcworld/AbC=.mcworld\""));
        assertTrue(toml, toml.contains("place = [{ src = \"files/\", dest = \"\" }, { src = \"config/mcmod/\", dest = \"mods/\" }]"));
        assertTrue(toml, toml.contains("type = \"mcmod\"\nsrc = \"content/mcmod/Hand.mcmod\""));
        assertTrue(toml, toml.contains("\"mods/Hand/config.toml\","));
        assertTrue(toml, toml.contains("name = \"My {{\\\"{{\\\"}}Pack}}\""));
        assertEquals("[*]a[?][[]b]", ModpackExport.literalGlob("*a?[b]"));
        assertEquals("my-pack-2", Modpack.slug(" My Pack 2! "));
        assertEquals("modpack", Modpack.slug("我的"));

        // Without LeviLamina it is a modpack still, of the game version only.
        List<ModpackExport.Pkg> none = new ArrayList<>();
        ModpackPlan content = ModpackExport.plan(ws, none, "android-arm64", new File(ws, GAME), game(GAME_VERSION));
        assertNull(content.leviLamina);
        String plain = new String(ModpackExport.manifest(content, Collections.emptySet(), ModpackMeta.defaults("x"), content.platform),
                StandardCharsets.UTF_8);
        assertTrue(plain, plain.contains("[variants.\"\".deps]\n\"@modpack\" = \"*\"\n\"" + MC + "\" = \"1.21.132\"\n"));
        assertFalse(plain, plain.contains("\"" + LL + "\""));
        try {
            ModpackExport.manifest(content, Collections.emptySet(), new ModpackMeta("not a module path", "1.0.0", "x", ""), content.platform);
            fail("accepted a bad id");
        } catch (IllegalArgumentException expected) {
            // lip's words
        }
    }

    @Test
    public void exportsAServerWorkspaceWithTheBuildHintOfItsGame() throws Exception {
        File ws = tmp.newFolder("server");
        write(ws, "worlds/Bedrock level/level.dat", "level");
        write(ws, "worlds/Bedrock level/levelname.txt", "Bedrock level\n");
        write(ws, "minecraftWorlds/ignored/level.dat", "level");
        List<ModpackExport.Pkg> none = Collections.emptyList();
        for (String hint : new String[] {"windows", "linux"}) {
            ModpackPlan plan = ModpackExport.plan(ws, none, "win-x64", ws, VersionsInternal.withBuildHint(game("1.21.130.03"), hint));
            assertEquals(hint, plan.game().buildHint());
            assertEquals("1.21.130", plan.game().release());
            List<String> worlds = new ArrayList<>();
            for (ModpackItem it : plan.items()) if (it.kind() == Kind.WORLD) worlds.add(it.id());
            assertEquals(Collections.singletonList("world:Bedrock level"), worlds);
            String toml = new String(ModpackExport.manifest(plan, Collections.emptySet(), ModpackMeta.defaults("Server"), plan.platform), StandardCharsets.UTF_8);
            assertTrue(toml, toml.contains("side = \"server\"\nplatform = \"win-x64\""));
            assertTrue(toml, toml.contains("\"@modpack\" = \"*\"\n\"" + MC + "#" + hint + "\" = \"1.21.130\"\n"));
            assertFalse(toml, toml.contains("bds") || toml.contains("side = \"client\""));
        }
        ModpackPlan client = ModpackExport.plan(ws, none, "win-x64", null, VersionsInternal.withBuildHint(game("1.21.130.03"), ""));
        assertEquals("", client.game().buildHint());
        String toml = new String(ModpackExport.manifest(client, Collections.emptySet(), ModpackMeta.defaults("C"), client.platform),
                StandardCharsets.UTF_8);
        assertTrue(toml, toml.contains("side = \"client\"") && toml.contains("\"" + MC + "\" = \"1.21.130\"\n"));
        assertFalse(toml, toml.contains(MC + "#"));
        for (String bad : new String[] {"Linux", "osx", "client"}) {
            try {
                ModpackExport.plan(ws, none, "win-x64", ws, VersionsInternal.withBuildHint(game("1.21.130.03"), bad));
                fail("planned the build hint " + bad);
            } catch (IllegalArgumentException expected) {
                // the build hint is checked when the plan is made
            }
        }
    }

    @Test
    public void theModuleExportsAServerWorkspaceThroughItsPublicApi() throws Exception {
        File ws = tmp.newFolder("public");
        write(ws, "worlds/W/level.dat", "level");
        write(ws, "worlds/W/levelname.txt", "W\n");
        StateFile state = new StateFile(4, "server", "linux-x64", null, Collections.emptyList());
        ModpackPlan plan = Modpack.plan(ws, state, VersionsInternal.withBuildHint(game("1.21.130.03"), "linux"), null);
        assertEquals("linux", plan.game().buildHint());
        assertNull(plan.loader());
        assertEquals(1, plan.items().size());
        assertFalse(plan.items().get(0).required());
        ModpackMeta meta = new ModpackMeta("modpack.local/s", "1.0.0", "S", "A server");
        String toml = new String(plan.manifest(Collections.<String>emptyList(), meta, "linux-x64"), StandardCharsets.UTF_8);
        assertTrue(toml, toml.contains("description = \"A server\""));
        assertTrue(toml, toml.contains("\"" + MC + "#linux\" = \"1.21.130\""));
        File out = new File(tmp.getRoot(), Modpack.fileName(meta));
        plan.write(ws, Collections.<String>emptyList(), meta, out, null);
        try (ZipFile z = new ZipFile(out)) {
            assertTrue(z.getEntry("lip.toml") != null && z.getEntry("content/mcworld/W.mcworld") != null);
        }
        Cancel cancel = new Cancel();
        cancel.cancel();
        File cancelled = new File(tmp.getRoot(), "cancelled.mcmodpack");
        try {
            plan.write(ws, Collections.<String>emptyList(), meta, cancelled, cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
        assertFalse(cancelled.exists());
        long before = out.length();
        try {
            plan.write(ws, null, meta, out, cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
        assertEquals("a failed export keeps the earlier one", before, out.length());
        try {
            plan.write(tmp.newFolder("other"), null, meta, cancelled, null);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_INVALID_ARGUMENT", e.code());
        }
        File[] left = tmp.getRoot().listFiles((d, n) -> n.endsWith(".tmp"));
        assertEquals(0, left.length);
        try {
            plan.manifest(Collections.<String>emptyList(), new ModpackMeta("not a module path", "1.0.0", "x", ""), "linux-x64");
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_INVALID_ARGUMENT", e.code());
        }
    }

    @Test
    public void aCancelledExportThrowsInterruptedIOException() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        ModpackPlan plan = ModpackExport.plan(ws, pkgs, "android-arm64", new File(ws, GAME), game(GAME_VERSION));
        Cancel cancel = new Cancel();
        cancel.cancel();
        try (OutputStream out = new FileOutputStream(new File(tmp.getRoot(), "cancelled.mcmodpack"))) {
            ModpackExport.write(plan, plan.root, Collections.emptySet(), ModpackMeta.defaults("x"), out, tmp.getRoot(), null, cancel);
            fail("wrote a cancelled export");
        } catch (java.io.InterruptedIOException expected) {
            // the export stops
        }
    }

    @Test
    public void refusesAnInstanceWithoutAGameVersion() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        for (String unknown : new String[] {null, "", "1.21", "custom", "1.21.x.1"}) {
            assertNull(unknown, game(unknown));
            try {
                Modpack.plan(ws, new StateFile(4, "client", "android-arm64", null, Collections.emptyList()), game(unknown), new File(ws, GAME), null);
                fail("planned an instance of game version " + unknown);
            } catch (LipException expected) {
                // the dialog says pkg_modpack_export_no_game_version
                assertEquals("ERR_PKG_INVALID_ARGUMENT", expected.code());
            }
        }
        assertEquals("1.21.132", ModpackExport.plan(ws, pkgs, "android-arm64", null, game("v1.21.132")).game().release());
        assertEquals("1.26.0", ModpackExport.plan(ws, pkgs, "android-arm64", null, game("1.26.00.5")).game().release());
    }

    private Engine offlineEngine(File target, String gameVersion) throws Exception {
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new java.io.IOException("no network in this test: " + chain.request().url());
        }).build();
        TestEnvironment env = new TestEnvironment("UTC", Collections.<String>emptyList())
                .dirs(tmp.newFolder(), new File(tmp.getRoot(), "cache"))
                .transport(offline);
        GameProvider gp = new GameProvider() {
            @Override
            public GameVersion installed(File workspace, Cancel cancel) {
                return Versions.parseGame(gameVersion);
            }

            @Override
            public void install(File workspace, GameVersion version, String build, Reporter progress, Cancel cancel) {
                throw new UnsupportedOperationException();
            }
        };
        BedrockLayout layout = new BedrockLayout(GAME + "/behavior_packs", GAME + "/resource_packs", GAME + "/minecraftWorlds", false, null);
        EngineOptions opts = new EngineOptions("client", "android-arm64", null, false, layout);
        return EngineFactory.open(target, opts, new Host(gp, null, null, null, env));
    }

    private static PackageFileDocument readZipManifest(File zip) throws Exception {
        try (ArchiveSource a = Sources.zip(zip)) {
            return PackageFile.parse(a.open("lip.toml", null));
        }
    }

    @Test
    public void exportsAndInstallsAgain() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        // A content-only export (no remote packages), so that it installs offline.
        List<ModpackExport.Pkg> local = new ArrayList<>();
        local.add(pkgs.get(3));
        ModpackPlan plan = ModpackExport.plan(ws, local, "android-arm64", new File(ws, GAME), game(GAME_VERSION));
        ModpackMeta meta = ModpackMeta.defaults("My Pack");
        File zip = new File(tmp.getRoot(), Modpack.fileName(meta));
        assertEquals("My Pack-1.0.0.mcmodpack", zip.getName());
        long[] last = {0};
        Set<String> excluded = new HashSet<>(Arrays.asList("mod:LeviLamina", "mod:Remote"));
        try (OutputStream out = new FileOutputStream(zip)) {
            ModpackExport.write(plan, plan.root, excluded, meta, out, tmp.getRoot(), (done, total) -> last[0] = done, new Cancel());
        }
        assertEquals(plan.size(excluded), last[0]);
        try (ZipFile z = new ZipFile(zip)) {
            assertEquals("lip.toml", z.entries().nextElement().getName());
            ZipEntry world = z.getEntry("content/mcworld/AbC=.mcworld");
            assertEquals(ZipEntry.STORED, world.getMethod());
            // A mod no package installed is an embedded mcmod asset, never files/ (its configuration aside).
            assertNull(z.getEntry("files/mods/Hand/hand.so"));
            assertTrue(z.getEntry("content/mcmod/Hand.mcmod") != null);
            assertNull(z.getEntry("files/mods/Hand/config.toml"));
            assertTrue(z.getEntry("config/mcmod/Hand/config.toml") != null);
            assertNull(z.getEntry("config/mods/Hand/config.toml")); // lip's layout only, as lip and LeviLauncher write
            assertNull(z.getEntry("config/mcmod/Remote/config/settings.json")); // left out with its mod
            assertNull(z.getEntry("files/mods/Remote/remote.so"));
            assertNull(z.getEntry("files/mods/Remote/data/config.json"));
            assertTrue(z.getEntry("files/local/readme.txt") != null);
            for (java.util.Enumeration<? extends ZipEntry> e = z.entries(); e.hasMoreElements(); ) {
                String name = e.nextElement().getName();
                assertFalse(name, name.contains(".lip/") || name.contains("LeviLamina"));
            }
        }
        PackageFileDocument doc = readZipManifest(zip);
        assertEquals("modpack.local/my-pack", doc.id());
        assertEquals("My Pack", doc.info().name());
        Entry entry = doc.selectEntry("", "client", "android-arm64");
        assertTrue(entry.modpack());
        assertEquals(Collections.singletonList(new Dependency(MC, "1.21.132")), entry.deps());

        File other = tmp.newFolder("other");
        try {
            offlineEngine(other, "1.21.131.1").install(Collections.singletonList(zip.getPath()), new OperationOptions(false, false, false), new Cancel());
            fail("installed on another game version");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED, e.code());
            assertTrue(e.getMessage(), e.getMessage().contains("The game 1.21.132"));
        }
        assertFalse(new File(other, "mods/Hand").exists());

        File target = tmp.newFolder("target");
        Engine engine = offlineEngine(target, GAME_VERSION);
        engine.install(Collections.singletonList(zip.getPath()), new OperationOptions(false, false, false), new Cancel());
        assertEquals("h", read(target, "mods/Hand/hand.so"));
        assertEquals("y = 2", read(target, "mods/Hand/config.toml"));
        assertFalse(new File(target, "mods/Remote").exists());
        assertEquals("local", read(target, "local/readme.txt"));
        assertEquals("js", read(target, GAME + "/behavior_packs/" + PACK_UUID + "/main.js"));
        assertEquals("db", read(target, GAME + "/minecraftWorlds/My World/db/CURRENT"));
        assertTrue(read(target, GAME + "/minecraftWorlds/My World/world_behavior_packs.json").contains(PACK_UUID));
    }

    /**
     * A modpack export reads back as a modpack whose game dependency and LeviLamina dependency set up the game of the
     * exported instance, as ModpackImport reads it; one without LeviLamina sets up by its game dependency alone.
     */
    @Test
    public void exportedModpackImportsOnItsGame() throws Exception {
        List<ModpackExport.Pkg> pkgs = new ArrayList<>();
        File ws = instance(pkgs);
        ModpackPlan plan = ModpackExport.plan(ws, pkgs, "android-arm64", new File(ws, GAME), game(MC_VERSION));
        File zip = new File(tmp.getRoot(), "modpack.zip");
        try (OutputStream out = new FileOutputStream(zip)) {
            ModpackExport.write(plan, plan.root, Collections.emptySet(), ModpackMeta.defaults("My Pack"), out, tmp.getRoot(), (done, total) -> { }, new Cancel());
        }
        PackageFileDocument doc = readZipManifest(zip);
        Entry entry = doc.selectEntry("", "client", "android-arm64");
        assertTrue(entry != null);
        assertTrue(entry.modpack());
        List<String> llRanges = new ArrayList<>(), gameRanges = new ArrayList<>();
        for (Dependency d : entry.deps()) {
            String id = d.key();
            if (SourceChecks.isClientGameDependency(id)) gameRanges.add(d.range());
            int hash = id.indexOf('#');
            if (hash >= 0) id = id.substring(0, hash);
            if (id.toLowerCase(Locale.ROOT).equals(LL.toLowerCase(Locale.ROOT))) llRanges.add(d.range());
        }
        assertEquals(Collections.singletonList("1.4.0"), llRanges);
        assertEquals(Collections.singletonList("1.26.60"), gameRanges);
        assertTrue(Versions.gameSatisfies(Versions.parseGame(MC_VERSION), gameRanges.get(0)));

        Map<String, List<String>> raw = new LinkedHashMap<>();
        raw.put("1.26.61.02", Arrays.asList("1.4.0"));
        raw.put("1.26.60.05", Arrays.asList("1.4.0"));
        List<GameVersion> releases = Arrays.asList(Versions.parseGame("1.26.61.2"), Versions.parseGame("1.26.60.5"));
        SetupTarget t = Catalog.setupTarget(llRanges, gameRanges, LoaderLists.of(raw), releases);
        assertEquals("1.26.60.5", t.game().build());
        assertEquals("1.4.0", t.loader());
        SetupTarget gameOnly = Catalog.setupTarget(Collections.<String>emptyList(), gameRanges, null, releases);
        assertEquals("1.26.60.5", gameOnly.game().build());
        assertNull(gameOnly.loader());
    }

    @Test
    public void namesTheFileAsAModpack() {
        assertEquals("My Pack-1.2.0.mcmodpack", Modpack.fileName(new ModpackMeta("modpack.local/my-pack", "1.2.0", " My Pack ", "")));
        assertEquals("modpack-local-x-1.0.0.mcmodpack", Modpack.fileName(new ModpackMeta("modpack.local/x", "1.0.0", "", "")));
        assertEquals("a_b_c-1.0.0.mcmodpack", Modpack.fileName(new ModpackMeta("x", "1.0.0", "a/b:c", "")));
        assertTrue(Modpack.isModpackFile("pack.MCMODPACK"));
        assertFalse(Modpack.isModpackFile("pack.mcmod"));
        assertFalse(Modpack.isModpackFile("pack.mcmodpack.zip"));
        assertFalse(Modpack.isModpackFile(null));
    }

    @Test
    public void readsModConfigurationAsLipDoes() throws Exception {
        File mod = tmp.newFolder("m");
        write(mod, "config/a.json", "");
        write(mod, "config/b/c.TOML", "");
        write(mod, "config/readme.md", "");
        write(mod, "config.toml", "");
        write(mod, "data/config.json", "");
        assertEquals(Arrays.asList("config/a.json", "config/b/c.TOML", "config.toml"), ModpackExport.modConfigFiles(mod));
        assertTrue(ModpackExport.isConfigPath("mods/m/config/x/y.json"));
        assertTrue(ModpackExport.isConfigPath("mods/m/config.json"));
        assertFalse(ModpackExport.isConfigPath("mods/m/data/config.json"));
        assertFalse(ModpackExport.isConfigPath("mods/m/config/readme.md"));
    }
}
