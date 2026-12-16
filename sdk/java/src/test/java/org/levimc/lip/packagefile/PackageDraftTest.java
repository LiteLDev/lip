package org.levimc.lip.packagefile;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.catalog.CatalogModels;
import org.levimc.lip.engine.SemVer;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/** The package file editor: drafts, the text it writes, the ranges it offers, and what it checks. */
public class PackageDraftTest {
    @Rule
    public TemporaryFolder temporary = new TemporaryFolder();

    private static final String COMMENTED = """
            # The package of the tests.
            format = 4
            id = "github.com/owner/repo" # the repository
            version = "1.0.0"
            custom = "kept"

            # People read this.
            [info]
            name = "Repo"
            extra = 1

            [[variants.""]]
            side = "server"
            platform = "win-x64"
            note = "unknown key"

            # The dependencies.
            [variants."".deps]
            "github.com/LiteLDev/LeviLamina" = "1.0.0"

            [[variants."".assets]]
            type = "self"

            [[variants.lua]]
            side = "server"
            platform = "win-x64"
            """;

    private static JsonObject written(String toml) {
        return TomlJson.parse(toml);
    }

    private static PackageFileText file(String toml) {
        return new PackageFileText(new File("lip.toml"), toml, written(toml), false);
    }

    @Test
    public void createIsWhatLipPkgInitWrites() {
        JsonObject json = PackageDraft.create("github.com/owner/repo").toJson();

        assertEquals(JsonParser.parseString("""
                { "format": 4, "id": "github.com/owner/repo", "version": "0.1.0",
                  "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } }
                """), json);
        assertEquals(PackageFiles.initial("github.com/owner/repo"), json);
        assertNull(PackageDraftChecks.document(json));
    }

    @Test
    public void readThenToJsonIsTheSameValue() {
        JsonObject written = written(COMMENTED);

        JsonObject json = PackageDraft.read(written).toJson(written);

        assertEquals(written, json);
    }

    @Test
    public void readEmbeddedAssetKeepsSrcAndNeedsNoUrls() {
        String toml = """
                format = 4
                id = "example.com/pack"
                version = "1.0.0"

                [[variants.""]]
                side = "server"
                platform = "win-x64"
                assets = [{ type = "mcworld", src = "content/worlds/w.mcworld" }]
                """;

        PackageDraft draft = PackageDraft.read(written(toml));
        List<AssetDraft> assets = draft.variants.get(0).entries.get(0).assets;

        assertEquals(1, assets.size());
        assertEquals("content/worlds/w.mcworld", assets.get(0).src);
        assertNull(PackageDraftChecks.urls(assets.get(0)));
        assertEquals(written(toml), draft.toJson());
    }

    @Test
    public void readKeyOfAnotherTypeThrows() {
        assertReadThrows("format = 4\nversion = 1\nid = \"a.b/c\"");
    }

    @Test
    public void readOtherFormatThrows() {
        assertReadThrows("format = 5\nid = \"a.b/c\"\nversion = \"1.0.0\"");
        assertReadThrows("format = \"4\"\nid = \"a.b/c\"\nversion = \"1.0.0\"");
    }

    private static void assertReadThrows(String toml) {
        try {
            PackageDraft.read(written(toml));
            fail("read " + toml);
        } catch (PackageDraftException expected) {
            // As it should.
        }
    }

    @Test
    public void toJsonKeepsEmptyTablesThatWereThere() {
        JsonObject written = written("""
                format = 4
                id = "a.b/c"
                version = "1.0.0"

                [info]

                [[variants.""]]
                side = "server"
                platform = "win-x64"
                hooks = {}
                """);

        assertEquals(written, PackageDraft.read(written).toJson(written));
    }

    @Test
    public void updateChangedVersionKeepsCommentsAndUnknownKeys() {
        PackageFileText file = file(COMMENTED);
        PackageDraft draft = PackageDraft.read(file.written);
        draft.version = "1.1.0";

        PackageFileUpdate update = PackageFileStore.update(file, draft);

        assertTrue(update.keepsText);
        assertTrue(update.changed);
        assertEquals(COMMENTED.replace("version = \"1.0.0\"", "version = \"1.1.0\""), update.text);
    }

    @Test
    public void updateUnchangedIsTheTextAsItIs() {
        PackageFileText file = file(COMMENTED);

        PackageFileUpdate update = PackageFileStore.update(file, PackageDraft.read(file.written));

        assertFalse(update.changed);
        assertEquals(COMMENTED, update.text);
    }

    @Test
    public void updateAddedAndRemovedValuesKeepsTheRest() {
        PackageFileText file = file(COMMENTED);
        PackageDraft draft = PackageDraft.read(file.written);
        draft.description = "Does things";
        draft.name = "";
        EntryDraft entry = draft.variants.get(0).entries.get(0);
        entry.dependencies.add(new DependencyDraft("github.com/acme/alpha", ">=1.2.0 <1.3.0"));
        AssetDraft zip = new AssetDraft();
        zip.type = "zip";
        zip.urls.add("https://example.com/a.zip");
        entry.assets.add(zip);
        entry.preserve.add("config/");
        EntryDraft linux = new EntryDraft();
        linux.platform = "linux-x64";
        draft.variants.get(1).entries.add(linux);
        VariantDraft client = new VariantDraft();
        client.name = "client";
        EntryDraft clientEntry = new EntryDraft();
        clientEntry.side = "client";
        client.entries.add(clientEntry);
        draft.variants.add(client);

        PackageFileUpdate update = PackageFileStore.update(file, draft);

        assertTrue(update.text, update.keepsText);
        assertTrue(update.text.contains("# The package of the tests."));
        assertTrue(update.text.contains("# The dependencies."));
        assertTrue(update.text.contains("custom = \"kept\""));
        assertTrue(update.text.contains("note = \"unknown key\""));
        assertFalse(update.text.contains("name = \"Repo\""));
        assertEquals(update.text, draft.toJson(file.written), written(update.text));
        assertNull(PackageDraftChecks.document(written(update.text)));
    }

    @Test
    public void updateRemovedEntryAndVariantKeepsTheRest() {
        PackageFileText file = file(COMMENTED);
        PackageDraft draft = PackageDraft.read(file.written);
        draft.variants.remove(1);
        draft.variants.get(0).entries.get(0).assets.clear();
        draft.variants.get(0).entries.get(0).dependencies.clear();

        PackageFileUpdate update = PackageFileStore.update(file, draft);

        assertTrue(update.text, update.keepsText);
        assertFalse(update.text.contains("lua"));
        assertFalse(update.text.contains("LeviLamina"));
        assertTrue(update.text.contains("# The package of the tests."));
        assertEquals(update.text, draft.toJson(file.written), written(update.text));
    }

    @Test
    public void updateNewFileIsWrittenWhole() {
        PackageFileUpdate update = PackageFileStore.update(
                new PackageFileText(new File("lip.toml"), null, null, false), PackageDraft.create("github.com/a/b"));

        assertEquals(TomlJson.serialize(PackageDraft.create("github.com/a/b").toJson()), update.text);
        assertTrue(update.keepsText);
    }

    /** The round trip of the editor: read, to JSON, update; the text that was not changed stays as it was. */
    @Test
    public void roundTripKeepsUntouchedText() throws Exception {
        File root = temporary.getRoot();
        Files.write(new File(root, "lip.toml").toPath(), COMMENTED.getBytes(StandardCharsets.UTF_8));
        PackageFileText file = PackageFileStore.read(root);
        PackageDraft draft = PackageDraft.read(file.written);
        assertEquals(file.written, draft.toJson(file.written));

        draft.variants.get(0).entries.get(0).dependencies.get(0).range = "^1.0.0";
        PackageFileUpdate update = PackageFileStore.update(file, draft);
        PackageFileStore.write(file, update.text);

        String text = new String(Files.readAllBytes(file.path.toPath()), StandardCharsets.UTF_8);
        assertEquals(COMMENTED.replace("LeviLamina\" = \"1.0.0\"", "LeviLamina\" = \"^1.0.0\""), text);
        assertEquals(draft.toJson(file.written), PackageFileStore.read(root).written);
    }

    @Test
    public void storeWritesAtomicallyAndSeesChanges() throws Exception {
        File root = temporary.getRoot();
        PackageFileText file = PackageFileStore.read(root);
        assertFalse(file.exists());
        assertTrue(PackageFileStore.unchanged(file));

        PackageFileStore.write(file, "format = 4\n");

        assertEquals("format = 4\n", new String(Files.readAllBytes(file.path.toPath()), StandardCharsets.UTF_8));
        assertFalse(new File(file.path.getPath() + ".tmp").exists());
        assertFalse(PackageFileStore.unchanged(file));
        assertTrue(PackageFileStore.unchanged(PackageFileStore.read(root)));
    }

    @Test
    public void storeKeepsTheByteOrderMark() throws Exception {
        File root = temporary.getRoot();
        File path = new File(root, "lip.toml");
        Files.write(path.toPath(), new byte[] {(byte) 0xEF, (byte) 0xBB, (byte) 0xBF, 'a', ' ', '=', ' ', '1'});
        PackageFileText file = PackageFileStore.read(root);
        assertTrue(file.bom);
        assertEquals("a = 1", file.text);

        PackageFileStore.write(file, "a = 2");

        byte[] bytes = Files.readAllBytes(path.toPath());
        assertEquals((byte) 0xEF, bytes[0]);
        assertEquals("a = 2", new String(bytes, 3, bytes.length - 3, StandardCharsets.UTF_8));
    }

    @Test
    public void storeRejectsInvalidUtf8() throws Exception {
        File root = temporary.getRoot();
        Files.write(new File(root, "lip.toml").toPath(), new byte[] {'a', '=', '"', (byte) 0xFF, '"'});
        try {
            PackageFileStore.read(root);
            fail("read invalid UTF-8");
        } catch (TomlFormatException expected) {
            // As it should.
        }
    }

    @Test
    public void rangePresetsAreRanges() {
        assertPreset(RangePreset.PATCH, "1.4.2", "~1.4.2");
        assertPreset(RangePreset.PATCH, "0.4.2-beta.1", "~0.4.2-beta.1");
        assertPreset(RangePreset.MINOR, "1.4.2", "^1.4.2");
        assertPreset(RangePreset.AT_LEAST, "1.4.2", ">=1.4.2");
        assertPreset(RangePreset.EXACT, "1.4.2", "1.4.2");
        assertPreset(RangePreset.ANY, "1.4.2", "*");
        assertEquals("~1.4.2", RangePresets.of(RangePreset.PATCH, SemVer.parse("1.4.2+build.5")));
    }

    private static void assertPreset(RangePreset preset, String version, String range) {
        SemVer parsed = SemVer.parse(version);
        assertEquals(range, RangePresets.of(preset, parsed));
        SemVer.Range parsedRange = SemVer.Range.parse(range);
        assertNotNull(parsedRange);
        assertTrue(parsedRange.matches(parsed));
        assertEquals(preset, RangePresets.match(range, parsed));
    }

    @Test
    public void rangePresetPatchHasThePatchVersionsNotLower() {
        SemVer.Range range = SemVer.Range.parse(RangePresets.of(RangePreset.PATCH, SemVer.parse("1.4.2")));

        assertTrue(range.matches("1.4.9"));
        assertFalse(range.matches("1.4.1"));
        assertFalse(range.matches("1.5.0"));
        assertFalse(range.matches("1.5.0-rc.1"));
        assertEquals(SemVer.parse("1.4.2"), RangePresets.start("~1.4.2"));
    }

    @Test
    public void rangePresetPatchMatchesTheFormerSpelling() {
        SemVer version = SemVer.parse("1.4.2");

        assertEquals(RangePreset.PATCH, RangePresets.match(">=1.4.2 <1.5.0", version));
        assertEquals(version, RangePresets.start(">=1.4.2 <1.5.0"));
        assertNull(RangePresets.start("not a range"));
    }

    @Test
    public void checksId() {
        assertEquals(DraftProblemKind.REQUIRED, PackageDraftChecks.id("").kind);
        assertEquals(DraftProblemKind.NOT_MODULE_PATH, PackageDraftChecks.id("not a path").kind);
    }

    @Test
    public void checksVersion() {
        assertEquals(DraftProblemKind.LEADING_V, PackageDraftChecks.version("v1.0.0").kind);
        assertEquals(DraftProblemKind.NOT_VERSION, PackageDraftChecks.version("1.0").kind);
        assertEquals(DraftProblemKind.REQUIRED, PackageDraftChecks.version("").kind);
    }

    @Test
    public void checksValidValuesHaveNoProblem() {
        assertNull(PackageDraftChecks.id("github.com/owner/repo"));
        assertNull(PackageDraftChecks.version("1.0.0-beta.1"));
        assertNull(PackageDraftChecks.version("{{ x }}"));
        assertNull(PackageDraftChecks.range(">=1.0.0 <2.0.0"));
        assertNull(PackageDraftChecks.glob("config/**/*.json"));
        assertNull(PackageDraftChecks.dest(new PlaceDraft("bin/", "plugins/")));
        assertFalse(PackageDraftChecks.hasProblems(PackageDraft.read(written(COMMENTED))));
    }

    @Test
    public void checksModpackEntryMayHaveManyMcmodAssets() {
        JsonObject written = written("""
                format = 4
                id = "example.com/pack"
                version = "1.0.0"

                [[variants.""]]
                side = "server"
                platform = "win-x64"
                deps = { "@modpack" = "*" }
                assets = [{ type = "mcmod", urls = ["https://example.com/a.zip"] },
                          { type = "mcmod", urls = ["https://example.com/b.zip"] }]
                """);
        assertNull(PackageDraftChecks.document(written));
        assertFalse(PackageDraftChecks.hasProblems(PackageDraft.read(written)));
        PackageDraft notModpack = PackageDraft.read(written);
        notModpack.variants.get(0).entries.get(0).dependencies.clear();
        assertTrue(PackageDraftChecks.hasProblems(notModpack));
    }

    @Test
    public void missingRequiredKeysAreNotWritten() {
        JsonObject written = written("""
                format = 4
                id = "a.b/c"
                version = "1.0.0"

                [[variants.""]]
                platform = "win-x64"
                """);

        assertEquals(written, PackageDraft.read(written).toJson(written));
    }

    @Test
    public void checksBedrockContentAssetNeedsUrlsAndHasNoPlace() {
        for (String type : Arrays.asList("mcpack", "mcaddon", "mcworld")) {
            assertNull(PackageDraftChecks.assetType(type));
            AssetDraft asset = new AssetDraft();
            asset.type = type;
            assertEquals(DraftProblemKind.URLS_REQUIRED, PackageDraftChecks.urls(asset).kind);
            asset.place.add(new PlaceDraft());
            assertEquals(DraftProblemKind.PLACE_NOT_ALLOWED, PackageDraftChecks.placeAllowed(asset).kind);
            assertFalse(AssetDraft.allowsPlace(type));
        }
    }

    @Test
    public void checksInvalidValuesSayWhy() {
        assertEquals(DraftProblemKind.NOT_RANGE, PackageDraftChecks.range(">>1").kind);
        assertEquals(DraftProblemKind.NOT_HTTPS, PackageDraftChecks.logo("http://x").kind);
        assertEquals(DraftProblemKind.NOT_GLOB, PackageDraftChecks.glob("/abs").kind);
        assertEquals(DraftProblemKind.DEST_MUST_BE_FILE, PackageDraftChecks.dest(new PlaceDraft("a.txt", "dir/")).kind);
        assertEquals(DraftProblemKind.NOT_PATH, PackageDraftChecks.src(new PlaceDraft("../x", "")).kind);
        EntryDraft a = new EntryDraft(), b = new EntryDraft();
        assertEquals(DraftProblemKind.DUPLICATE_ENVIRONMENT, PackageDraftChecks.platform(a, Arrays.asList(a, b)).kind);
        DependencyDraft x = new DependencyDraft("github.com/a/b", "*");
        DependencyDraft y = new DependencyDraft("github.com/A/B", "*");
        assertEquals(DraftProblemKind.DUPLICATE_DEPENDENCY, PackageDraftChecks.dependencyKey(x, Arrays.asList(x, y)).kind);
        assertEquals(DraftProblemKind.NOT_DEPENDENCY_KEY,
                PackageDraftChecks.dependencyKey(new DependencyDraft("a@1", ""), Collections.emptyList()).kind);
        assertEquals(DraftProblemKind.NOT_VARIANT, PackageDraftChecks.variantName("Bad", Arrays.asList("Bad")).kind);
        assertNotNull(PackageDraftChecks.document(written("format = 4")));
    }

    @Test
    public void checksFakeDependencies() {
        DependencyDraft modpack = new DependencyDraft("@modpack", "*");
        DependencyDraft library = new DependencyDraft("@library", "*");
        assertNull(PackageDraftChecks.dependencyKey(modpack, Arrays.asList(modpack, library)));
        assertNull(PackageDraftChecks.dependencyKey(library, Arrays.asList(modpack, library)));
        assertNull(PackageDraftChecks.dependencyRange(modpack));
        assertNull(PackageDraftChecks.dependencyRange(library));
        assertEquals(DraftProblemKind.NOT_FAKE_DEPENDENCY_RANGE,
                PackageDraftChecks.dependencyRange(new DependencyDraft("@modpack", "^1")).kind);
        assertEquals(DraftProblemKind.NOT_FAKE_DEPENDENCY_RANGE,
                PackageDraftChecks.dependencyRange(new DependencyDraft("@library", "1.0.0")).kind);
        DependencyDraft other = new DependencyDraft("@foo", "anything");
        assertEquals(DraftProblemKind.IGNORED_FAKE_DEPENDENCY,
                PackageDraftChecks.dependencyKey(other, Collections.emptyList()).kind);
        assertNull(PackageDraftChecks.dependencyRange(other));
        assertEquals(DraftProblemKind.DUPLICATE_DEPENDENCY, PackageDraftChecks.dependencyKey(modpack,
                Arrays.asList(modpack, new DependencyDraft("@modpack", ""))).kind);

        PackageDraft draft = PackageDraft.create("github.com/a/b");
        draft.variants.get(0).entries.get(0).dependencies.add(other);
        draft.variants.get(0).entries.get(0).dependencies.add(library);
        assertFalse(PackageDraftChecks.hasProblems(draft));
    }

    @Test
    public void checksGameDependencies() {
        for (String key : Arrays.asList("minecraft", "minecraft#windows", "minecraft#linux", "bds", "bds#linux",
                "github.com/LiteLDev/Minecraft#linux")) {
            assertNull(key, PackageDraftChecks.dependencyKey(new DependencyDraft(key, "1.21.130"),
                    Collections.emptyList()));
        }
        assertEquals(DraftProblemKind.NOT_DEPENDENCY_KEY, PackageDraftChecks.dependencyKey(
                new DependencyDraft("minecraft#arm", "*"), Collections.emptyList()).kind);
        DependencyDraft minecraft = new DependencyDraft("minecraft#linux", "*");
        assertEquals(DraftProblemKind.DUPLICATE_DEPENDENCY, PackageDraftChecks.dependencyKey(minecraft,
                Arrays.asList(minecraft, new DependencyDraft("bds#linux", "*"))).kind);
    }

    @Test
    public void parserReadsFakeAndGameDependencies() {
        PackageDocument document = PackageFileParser.parse(written("""
                format = 4
                id = "a.b/c"
                version = "1.0.0"

                [[variants.""]]
                side = "server"
                platform = "win-x64"
                deps = { "@library" = "*", "@whatever" = "not a range", minecraft = "1.21.130", "bds#linux" = "*" }
                """));
        PackageDocument.Entry entry = document.variants.get("").get(0);
        assertTrue(entry.library);
        assertFalse(entry.modpack);
        assertEquals(Arrays.asList("github.com/LiteLDev/minecraft", "github.com/LiteLDev/bds#linux"),
                new ArrayList<>(entry.deps.keySet()));
        for (String deps : Arrays.asList("{ \"@library\" = \"1\" }", "{ \"@modpack\" = \"^1\" }",
                "{ \"minecraft#arm\" = \"*\" }", "{ \"bds#client\" = \"*\" }")) {
            try {
                PackageFileParser.parse(written("format = 4\nid = \"a.b/c\"\nversion = \"1.0.0\"\n[[variants.\"\"]]\n"
                        + "side = \"server\"\nplatform = \"win-x64\"\ndeps = " + deps + "\n"));
                fail(deps);
            } catch (IllegalArgumentException expected) {
                // As it should.
            }
        }
    }

    // The catalogue's data types are read-only: these helpers write the JSON of a file of the catalogue and parse it.
    private static com.google.gson.JsonObject version(String version, Integer format, String... builds) {
        com.google.gson.JsonObject v = new com.google.gson.JsonObject();
        v.addProperty("version", version);
        v.addProperty("format", format);
        com.google.gson.JsonObject variants = new com.google.gson.JsonObject();
        for (String build : builds) {
            String[] vs = build.split("/", -1);
            com.google.gson.JsonObject e = new com.google.gson.JsonObject();
            e.addProperty("side", vs[1]);
            e.addProperty("platform", "win-x64");
            e.add("deps", new com.google.gson.JsonObject());
            if (!variants.has(vs[0])) variants.add(vs[0], new com.google.gson.JsonArray());
            variants.getAsJsonArray(vs[0]).add(e);
        }
        v.add("variants", variants);
        return v;
    }

    private static CatalogModels.Detail detail(com.google.gson.JsonObject... versions) {
        com.google.gson.JsonObject d = new com.google.gson.JsonObject();
        d.addProperty("id", "github.com/acme/alpha");
        com.google.gson.JsonArray list = new com.google.gson.JsonArray();
        for (com.google.gson.JsonObject v : versions) list.add(v);
        d.add("versions", list);
        return CatalogModels.Detail.parse(d.toString());
    }

    @Test
    public void dependencyChecksFindTheNewestVersionInTheRange() {
        PackageLookup lookup = PackageLookup.of(detail(version("1.4.3", 4, "/server"), version("1.4.2", 4, "/server"),
                version("1.5.0", 4, "/server")));

        RemoteCheck ok = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha", ">=1.4.2 <1.5.0"), lookup);
        RemoteCheck none = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha", "2.0.0"), lookup);
        RemoteCheck variant = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha#lua", "*"), lookup);
        RemoteCheck failed = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha", "*"),
                PackageLookup.failed("offline"));

        assertEquals(new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, "1.4.3"), ok);
        assertEquals(new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VERSION_IN_RANGE, "1.5.0"), none);
        assertEquals(new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VARIANT, "lua"), variant);
        assertEquals(RemoteStatus.UNKNOWN, failed.status);
    }

    @Test
    public void dependencyChecksWithVersionsOnly() {
        PackageLookup lookup = PackageLookup.of(Arrays.asList(SemVer.parse("1.0.0"), SemVer.parse("1.2.0")));

        assertEquals(new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, "1.2.0"),
                DependencyChecks.check(new DependencyDraft("github.com/x/y", "1.*"), lookup));
        assertEquals(new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NOT_FOUND, null),
                DependencyChecks.check(new DependencyDraft("github.com/x/y", "*"), PackageLookup.of(
                        Collections.<SemVer>emptyList())));
    }

    // A tooth.json's client build is a variant of its own ("client", "client_lua") of the package, though the
    // catalogue lists it under "" or "lua"; a lip.toml version has no such variant.
    @Test
    public void dependencyChecksClientVariantsOfAToothJson() {
        PackageLookup lookup = PackageLookup.of(detail(
                version("2.0.0", 4, "/server", "/client"),
                version("1.1.0", null, "/server", "/client", "lua/server", "lua/client"),
                version("1.0.0", null, "/server", "client/client")));

        RemoteCheck client = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha#client", "*"), lookup);
        RemoteCheck clientLua = DependencyChecks.check(new DependencyDraft("github.com/acme/alpha#client_lua", "*"),
                lookup);
        RemoteCheck clientOther = DependencyChecks.check(
                new DependencyDraft("github.com/acme/alpha#client_other", "*"), lookup);

        assertEquals(new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, "1.1.0"), client);
        List<String> versions = new ArrayList<>();
        for (SemVer v : lookup.versionsOf("client")) versions.add(v.toString());
        assertEquals(Arrays.asList("1.1.0", "1.0.0"), versions);
        assertEquals(new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, "1.1.0"), clientLua);
        assertEquals(new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VARIANT, "client_other"), clientOther);
    }

    @Test
    public void dependencyVariantIsAfterTheHash() {
        Map<String, String> cases = new HashMap<>();
        cases.put("github.com/a/b", "");
        cases.put("github.com/a/b#lua", "lua");
        for (Map.Entry<String, String> c : cases.entrySet()) {
            assertEquals(c.getValue(), DependencyChecks.variant(c.getKey()));
        }
    }
}
