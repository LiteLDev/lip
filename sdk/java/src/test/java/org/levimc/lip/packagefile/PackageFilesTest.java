package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;
import org.levimc.lip.internal.toml.*;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Deque;
import java.util.List;
import java.util.function.Function;

/** lip pkg init and lip pkg migrate (protocol/lip-pkg.1.scd; protocol/lip-compatibility.7.scd, "lip pkg migrate"). */
public class PackageFilesTest {
    private static final String UUID3 = "289f771f-2c9a-4d73-9f3f-8492495a924d";

    @Rule
    public TemporaryFolder temporary = new TemporaryFolder();

    /** Answers questions from a queue; with no answer left it cannot ask, like a redirected terminal. */
    private static final class FakeAsker implements Asker {
        final Deque<String> answers;
        final List<String> questions = new ArrayList<>();
        final List<String> warnings = new ArrayList<>();
        final List<String> notes = new ArrayList<>();

        FakeAsker(String... answers) {
            this.answers = new ArrayDeque<>(Arrays.asList(answers));
        }

        @java.lang.Override
        public String askValid(String question, Function<String, String> validate) {
            while (true) {
                questions.add(question);
                String answer = answers.poll();
                if (answer == null) return null;
                answer = answer.trim();
                String error = validate.apply(answer);
                if (error == null) return answer;
                warnings.add(error);
            }
        }

        @java.lang.Override
        public void note(String note) {
            notes.add(note);
        }
    }

    private File directory() {
        return temporary.getRoot();
    }

    private void tooth(String json) throws Exception {
        Files.write(new File(directory(), "tooth.json").toPath(), json.getBytes(StandardCharsets.UTF_8));
    }

    private String text() throws Exception {
        return new String(Files.readAllBytes(new File(directory(), "lip.toml").toPath()), StandardCharsets.UTF_8);
    }

    /** The package file migrated, as lip reads it, templates rendered; it must be valid. */
    private PackageDocument migrated() throws Exception {
        return PackageFileParser.parseToml(text().getBytes(StandardCharsets.UTF_8));
    }

    private static String format3(String rest) {
        return "{\"format_version\": 3, \"format_uuid\": \"" + UUID3 + "\", " + rest + "}";
    }

    @Test
    public void initWritesExactlyTheMembers() throws Exception {
        PackageFiles.init(directory(), "github.com/owner/repo");

        assertEquals(JsonParser.parseString("""
                { "format": 4, "id": "github.com/owner/repo", "version": "0.1.0",
                  "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } }
                """), TomlJson.parse(text()));
        assertNull(PackageFileParser.check(text().getBytes(StandardCharsets.UTF_8)));
    }

    @Test
    public void initDoesNotReplaceAFile() throws Exception {
        Files.write(new File(directory(), "lip.toml").toPath(), "x = 1\n".getBytes(StandardCharsets.UTF_8));
        try {
            PackageFiles.init(directory(), "github.com/owner/repo");
            fail("init over lip.toml");
        } catch (PackageFileException expected) {
            assertEquals("x = 1\n", text());
        }
    }

    @Test
    public void initRejectsWhatIsNoPackageId() throws Exception {
        assertTrue(PackageFiles.checkId("not a path") != null);
        try {
            PackageFiles.init(directory(), "not a path");
            fail("init with a bad id");
        } catch (PackageFileException expected) {
            assertFalse(new File(directory(), "lip.toml").exists());
        }
    }

    @Test
    public void migrateWritesPackageFileAndDeletesToothJson() throws Exception {
        tooth(format3("""
                "tooth": "github.com/LiteLDev/LegacyMoney", "version": "0.22.0",
                "info": { "name": "Legacy Money", "description": "d", "tags": ["economy"],
                          "avatar_url": "https://example.com/a.png" },
                "variants": [
                  { "platform": "win-x64", "dependencies": { "github.com/LiteLDev/LeviLamina": "1.0.0" } },
                  { "label": "client", "platform": "win-x64",
                    "dependencies": { "github.com/LiteLDev/LeviLamina#client": "1.0.0" } },
                  { "label": "tool", "platform": "win-x64", "dependencies": { "github.com/a/tool": "1.0.0" } }
                ]
                """));
        FakeAsker asker = new FakeAsker();

        List<String> notes = PackageFiles.migrate(directory(), asker, null);

        assertTrue(asker.questions.isEmpty());
        assertTrue(notes.toString(), notes.isEmpty());
        assertFalse(new File(directory(), "tooth.json").exists());
        assertFalse(new File(directory(), "lip.toml.tmp").exists());
        JsonObject written = TomlJson.parse(text());
        assertEquals(Arrays.asList("format", "id", "version", "info", "variants"), new ArrayList<>(written.keySet()));
        assertEquals(JsonParser.parseString(
                "{\"name\":\"Legacy Money\",\"description\":\"d\",\"tags\":[\"economy\"],"
                        + "\"logo\":\"https://example.com/a.png\"}"), written.get("info"));
        PackageDocument document = migrated();
        assertEquals("0.22.0", document.version);
        assertEquals(Arrays.asList("server win-x64 github.com/LiteLDev/LeviLamina"), entries(document, ""));
        assertEquals(Arrays.asList("client win-x64 github.com/LiteLDev/LeviLamina#client"),
                entries(document, "client"));
        assertEquals(Arrays.asList("server win-x64 github.com/a/tool", "client win-x64 github.com/a/tool"),
                entries(document, "tool"));
    }

    private static List<String> entries(PackageDocument document, String variant) {
        List<String> out = new ArrayList<>();
        for (PackageDocument.Entry e : document.variants.get(variant)) {
            out.add(e.side + " " + e.platform + " " + String.join(",", e.deps.keySet()));
        }
        return out;
    }

    @Test
    public void migrateAgreesWithDeriveForEveryEntry() throws Exception {
        String json = format3("""
                "tooth": "github.com/o/tool", "version": "1.0.0",
                "variants": [
                  { "dependencies": { "github.com/o/common": ">=1.0.0" } },
                  { "platform": "win-*", "dependencies": { "github.com/o/win": "1.*" } },
                  { "label": "client", "platform": "win-x64",
                    "dependencies": { "github.com/o/c": "^2.0.0", "github.com/LiteLDev/LeviLamina#client": "1.0.0" } }
                ]
                """);
        tooth(json);

        PackageFiles.migrate(directory(), new FakeAsker("win-x64, win-arm64", "win-x64, linux-x64"), null);

        PackageDocument document = migrated();
        for (String variant : document.variants.keySet()) {
            for (PackageDocument.Entry entry : document.variants.get(variant)) {
                JsonObject derived = ToothCompat.derive(json.getBytes(StandardCharsets.UTF_8), entry.side,
                        entry.platform, null);
                JsonObject derivedEntry = derived.getAsJsonObject("variants").getAsJsonArray(variant).get(0)
                        .getAsJsonObject();
                JsonObject deps = derivedEntry.getAsJsonObject("deps");
                for (String key : deps.keySet()) assertEquals(deps.get(key).getAsString(), entry.deps.get(key));
                assertEquals(new ArrayList<>(derivedEntry.getAsJsonObject("deps").keySet()),
                        new ArrayList<>(entry.deps.keySet()));
            }
        }
        assertEquals(Arrays.asList(
                        "server win-x64", "client win-x64", "server linux-x64", "client linux-x64",
                        "server win-arm64", "client win-arm64"),
                sidesAndPlatforms(document, ""));
        assertEquals(Arrays.asList("client win-x64"), sidesAndPlatforms(document, "client"));
    }

    private static List<String> sidesAndPlatforms(PackageDocument document, String variant) {
        List<String> out = new ArrayList<>();
        for (PackageDocument.Entry e : document.variants.get(variant)) out.add(e.side + " " + e.platform);
        return out;
    }

    @Test
    public void migratePlatformPatternAsksForMatchingPlatformsOnce() throws Exception {
        tooth(format3("""
                "tooth": "github.com/o/tool", "version": "1.0.0",
                "variants": [
                  { "platform": "win-*", "dependencies": { "github.com/o/a": "1.0.0" } },
                  { "label": "lua", "platform": "win-*" },
                  { "platform": "linux-x64", "dependencies": { "github.com/o/b": "1.0.0" } }
                ]
                """));
        FakeAsker asker = new FakeAsker("linux-x64", "win-x64,win-arm64");

        PackageFiles.migrate(directory(), asker, null);

        assertEquals(2, asker.questions.size());
        for (String q : asker.questions) assertTrue(q, q.contains("'win-*'"));
        assertEquals(Arrays.asList("'linux-x64' does not match 'win-*'."), asker.warnings);
        PackageDocument document = migrated();
        assertEquals(Arrays.asList(
                "server win-x64 github.com/o/a", "client win-x64 github.com/o/a",
                "server win-arm64 github.com/o/a", "client win-arm64 github.com/o/a",
                "server linux-x64 github.com/o/b", "client linux-x64 github.com/o/b"), entries(document, ""));
        assertEquals(Arrays.asList("server win-x64", "client win-x64", "server win-arm64", "client win-arm64"),
                sidesAndPlatforms(document, "lua"));
    }

    @Test
    public void migratePlatformNotARidAsksForPlatforms() throws Exception {
        tooth(format3("""
                "tooth": "github.com/o/tool", "version": "1.0.0",
                "variants": [
                  { "platform": "windows/amd64", "dependencies": { "github.com/o/a": "1.0.0" } },
                  { "platform": "linux-x64", "dependencies": { "github.com/o/b": "1.0.0" } }
                ]
                """));
        FakeAsker asker = new FakeAsker("windows/amd64", "win-x64,win-arm64");

        PackageFiles.migrate(directory(), asker, null);

        assertEquals(2, asker.questions.size());
        assertTrue(asker.questions.get(0).contains("'windows/amd64'"));
        assertEquals(Arrays.asList(
                "server win-x64 github.com/o/a", "client win-x64 github.com/o/a",
                "server win-arm64 github.com/o/a", "client win-arm64 github.com/o/a",
                "server linux-x64 github.com/o/b", "client linux-x64 github.com/o/b"), entries(migrated(), ""));
    }

    @Test
    public void migrateQuestionWithoutTerminalThrowsAndChangesNothing() throws Exception {
        String json = format3("\"tooth\": \"example.com/engine\", \"version\": \"1.0.0\", \"variants\": [{\"label\": \"lua\"}]");
        tooth(json);
        try {
            PackageFiles.migrate(directory(), new FakeAsker(), null);
            fail("migrated without answers");
        } catch (PackageFileException expected) {
            assertTrue(expected.getMessage(), expected.getMessage().contains("without a platform"));
        }
        assertFalse(new File(directory(), "lip.toml").exists());
        assertEquals(json, new String(Files.readAllBytes(new File(directory(), "tooth.json").toPath()),
                StandardCharsets.UTF_8));
    }

    @Test
    public void migrateWithoutToothJsonOrWithLipTomlThrowsAndChangesNothing() throws Exception {
        try {
            PackageFiles.migrate(directory(), new FakeAsker(), null);
            fail("migrated nothing");
        } catch (PackageFileException expected) {
            assertFalse(new File(directory(), "lip.toml").exists());
        }
        tooth(format3("\"tooth\": \"example.com/a\", \"version\": \"1.0.0\", \"variants\": []"));
        Files.write(new File(directory(), "lip.toml").toPath(), "x = 1\n".getBytes(StandardCharsets.UTF_8));
        try {
            PackageFiles.migrate(directory(), new FakeAsker(), null);
            fail("migrated over lip.toml");
        } catch (PackageFileException expected) {
            assertEquals("x = 1\n", text());
            assertTrue(new File(directory(), "tooth.json").exists());
        }
    }

    @Test
    public void migrateInvalidToothJsonThrowsAndChangesNothing() throws Exception {
        for (String json : Arrays.asList("{\"format_version\": 4}", "{\"format_version\": 3}", "[]", "{,}")) {
            tooth(json);
            try {
                PackageFiles.migrate(directory(), new FakeAsker(), null);
                fail("migrated " + json);
            } catch (PackageFileException expected) {
                assertFalse(new File(directory(), "lip.toml").exists());
                assertTrue(new File(directory(), "tooth.json").exists());
            }
        }
    }

    @Test
    public void migrateLeviLaminaClientLabelMergesIntoDefaultVariantWithRaisedRange() throws Exception {
        tooth(format3("""
                "tooth": "github.com/engsr6982/FastMiner", "version": "0.21.1",
                "variants": [
                  { "platform": "win-x64", "dependencies": { "github.com/LiteLDev/LeviLamina": "26.60.*" },
                    "assets": [ { "type": "zip", "urls": ["https://example.com/server.zip"],
                      "placements": [ { "type": "dir", "src": "FastMiner/", "dest": "mods/FastMiner/" } ] } ] },
                  { "label": "client", "platform": "win-x64",
                    "dependencies": { "github.com/LiteLDev/LeviLamina#client": "26.60.*" },
                    "assets": [ { "type": "zip", "urls": ["https://example.com/client.zip"],
                      "placements": [ { "type": "dir", "src": "FastMiner/", "dest": "mods/FastMiner/" } ] } ] }
                ]
                """));

        List<String> notes = PackageFiles.migrate(directory(), new FakeAsker(), null);

        PackageDocument document = migrated();
        assertEquals(Arrays.asList(""), new ArrayList<>(document.variants.keySet()));
        List<PackageDocument.Entry> entries = document.variants.get("");
        assertEquals("server", entries.get(0).side);
        assertEquals("26.60.*", entries.get(0).deps.get("github.com/LiteLDev/LeviLamina"));
        assertEquals("https://example.com/server.zip", entries.get(0).assets.get(0).urls.get(0));
        assertEquals("client", entries.get(1).side);
        assertEquals("~26.60.8", entries.get(1).deps.get("github.com/LiteLDev/LeviLamina"));
        assertEquals("https://example.com/client.zip", entries.get(1).assets.get(0).urls.get(0));
        assertEquals(2, notes.size());
        assertTrue(notes.get(0), notes.get(0).startsWith("variants.client (client, win-x64).deps[\"github.com/"
                + "LiteLDev/LeviLamina#client\"]: became \"github.com/LiteLDev/LeviLamina\" = \"~26.60.8\"."));
        assertTrue(notes.get(0), notes.get(0).contains("The range '26.60.*' was raised to '~26.60.8'"));
        assertTrue(notes.get(1), notes.get(1).startsWith(
                "variants.client (client, win-x64): became an entry of the variant \"\""));
    }

    @Test
    public void migrateWritesTheGameAsMinecraft() throws Exception {
        tooth(format3("""
                "tooth": "example.com/mod", "version": "1.0.0",
                "variants": [
                  { "platform": "win-x64", "dependencies": { "github.com/LiteLDev/bds": "1.21.130",
                                                             "github.com/LiteLDev/LeviLamina": "1.*" } },
                  { "platform": "linux-x64", "dependencies": { "github.com/LiteLDev/bds#linux": "1.21.130",
                                                               "github.com/LiteLDev/LeviLamina": "1.*" } },
                  { "label": "lua", "platform": "win-x64", "dependencies": { "github.com/LiteLDev/BDS#windows": "*" } }
                ]
                """));

        List<String> notes = PackageFiles.migrate(directory(), new FakeAsker(), null);

        String text = text();
        assertFalse(text, text.toLowerCase(java.util.Locale.ROOT).contains("bds"));
        PackageDocument document = migrated();
        assertEquals(Arrays.asList(
                "server win-x64 github.com/LiteLDev/minecraft,github.com/LiteLDev/LeviLamina",
                "server linux-x64 github.com/LiteLDev/minecraft#linux,github.com/LiteLDev/LeviLamina"),
                entries(document, ""));
        assertEquals(Arrays.asList("server win-x64 github.com/LiteLDev/minecraft#windows",
                "client win-x64 github.com/LiteLDev/minecraft#windows"), entries(document, "lua"));
        assertEquals(notes.toString(), 3, notes.size());
        assertTrue(notes.get(0), notes.get(0).startsWith("variants (label '').dependencies[\"github.com/LiteLDev/bds\"]:"
                + " became \"github.com/LiteLDev/minecraft\""));
    }

    @Test
    public void raiseToPackageFile() {
        String[][] cases = {
                {">=26.60.9", ">=26.60.9"},
                {"*", ">=26.60.8"},
                {">=26.60.8-rc.1", ">=26.60.8"},
                {"26.60.7 || >=26.70.0", ">=26.70.0"},
                {"^26.0.0", "^26.60.8"},
                {"26.60.*", "~26.60.8"},
                {"<=26.60.7", null},
        };
        for (String[] c : cases) assertEquals(c[0], c[1], ToothMigrator.raiseToPackageFile(c[0]));
    }

    @Test
    public void migrateClientLabelWithClientEntryInDefaultIsKeptWithNote() throws Exception {
        tooth(format3("""
                "tooth": "example.com/mod", "version": "1.0.0",
                "variants": [
                  { "platform": "win-x64", "dependencies": { "example.com/lib": "1.*" } },
                  { "label": "client", "platform": "win-x64",
                    "dependencies": { "github.com/LiteLDev/LeviLamina#client": "26.60.*" } }
                ]
                """));

        List<String> notes = PackageFiles.migrate(directory(), new FakeAsker(), null);

        PackageDocument document = migrated();
        assertEquals(Arrays.asList("", "client"), new ArrayList<>(document.variants.keySet()));
        assertEquals(Arrays.asList("client win-x64 github.com/LiteLDev/LeviLamina"), entries(document, "client"));
        assertEquals(2, notes.size());
        assertTrue(notes.get(1), notes.get(1).startsWith("variants.client (client, win-x64): was kept, as the variant"
                + " \"\" already has an entry for the client and win-x64."));
    }

    @Test
    public void migrateUnmergeableVariantsThrows() throws Exception {
        tooth(format3("""
                "tooth": "example.com/mod", "version": "1.0.0",
                "variants": [
                  { "platform": "win-x64", "dependencies": { "example.com/lib": "1.*" } },
                  { "dependencies": { "example.com/lib": "2.*" } }
                ]
                """));
        try {
            PackageFiles.migrate(directory(), new FakeAsker("win-x64"), null);
            fail("merged");
        } catch (PackageFileException expected) {
            assertTrue(expected.getMessage(), expected.getMessage().contains("declares the same dependency"));
        }
    }

    @Test
    public void migrateUnsupportedAssetTypeLeavesOutTheEntryWithNote() throws Exception {
        tooth(format3("""
                "tooth": "example.com/mod", "version": "1.0.0",
                "variants": [
                  { "platform": "win-x64", "assets": [ { "type": "tgz", "urls": ["https://example.com/a.tgz"] } ] },
                  { "platform": "linux-x64" }
                ]
                """));

        List<String> notes = PackageFiles.migrate(directory(), new FakeAsker(), null);

        assertEquals(Arrays.asList("server linux-x64", "client linux-x64"), sidesAndPlatforms(migrated(), ""));
        assertEquals(1, notes.size());
        assertTrue(notes.get(0), notes.get(0).startsWith("variants (label '', win-x64).assets[0]: lip.toml has no"
                + " asset type \"tgz\""));
    }

    @Test
    public void migrateKeepsTemplates() throws Exception {
        tooth(format3("""
                "tooth": "github.com/test/tool", "version": "1.2.3",
                "info": { "name": "Tool", "description": "", "tags": [] },
                "variants": [ { "label": "", "platform": "win-x64",
                  "assets": [ { "type": "zip", "urls": [ "https://example.com/v{{version}}/tool-{{ version }}.zip" ] },
                              { "type": "self", "placements": [
                                { "type": "dir", "src": "out\\\\{{version}}", "dest": "./plugins/{{info.name}}" } ] } ],
                  "preserve_files": [ "{{info.name}}.json" ],
                  "scripts": { "install": [ "echo {{tooth}} {{info.name}}", "echo {{format_version}}",
                                            "echo {{ '{{' }}x}}" ] } } ]
                """));

        List<String> notes = PackageFiles.migrate(directory(), new FakeAsker(), null);

        String text = text();
        assertTrue(text, text.contains("\"https://example.com/v{{version}}/tool-{{ version }}.zip\""));
        assertTrue(text, text.contains("\"out/{{version}}/\""));
        assertTrue(text, text.contains("\"plugins/{{info.name}}/\""));
        assertTrue(text, text.contains("\"**/{{info.name}}.json\""));
        assertTrue(text, text.contains("\"echo {{id}} {{info.name}}\""));
        assertTrue(text, text.contains("\"echo 3\""));
        assertFalse(text, text.contains("\"echo {{x}}\""));
        PackageDocument.Entry entry = migrated().variants.get("").get(0);
        assertEquals("https://example.com/v1.2.3/tool-1.2.3.zip", entry.assets.get(0).urls.get(0));
        assertEquals("out/1.2.3/", entry.assets.get(1).place.get(0).src);
        assertEquals("plugins/Tool/", entry.assets.get(1).place.get(0).dest);
        assertEquals(Arrays.asList("**/Tool.json"), entry.preserve);
        assertEquals(Arrays.asList("echo github.com/test/tool Tool", "echo 3", "echo {{x}}"), entry.postInstall);
        assertEquals(1, notes.size());
        assertTrue(notes.get(0), notes.get(0).contains("preserve_files"));
    }

    @Test
    public void migrateFormat2VariablesBecomeTemplates() throws Exception {
        tooth("""
                {
                  "format_version": 2,
                  "tooth": "github.com/test/tool",
                  "version": "1.2.3",
                  "info": { "name": "Tool", "description": "", "author": "", "tags": [] },
                  "asset_url": "https://example.com/v$(version)/tool.zip",
                  "files": { "place": [ { "src": "bin/*", "dest": "tools/$(version)/" } ] },
                  "platforms": [ { "goos": "windows", "goarch": "amd64",
                    "commands": { "post_install": [ "echo $(path)" ] } } ]
                }
                """);

        PackageFiles.migrate(directory(), new FakeAsker(), null);

        String text = text();
        assertTrue(text, text.contains("\"https://example.com/v{{version}}/tool.zip\""));
        assertTrue(text, text.contains("\"tools/{{version}}/\""));
        assertTrue(text, text.contains("\"echo {{id}}\""));
        PackageDocument.Entry entry = migrated().variants.get("").get(0);
        assertEquals("https://example.com/v1.2.3/tool.zip", entry.assets.get(0).urls.get(0));
        assertEquals(Arrays.asList("echo github.com/test/tool"), entry.postInstall);
    }

    @Test
    public void droppedFieldsAreNoted() {
        JsonObject v3 = JsonParser.parseString(format3("""
                "tooth": "example.com/tool", "version": "1.0.0",
                "variants": [ { "scripts": { "post_install": ["a"], "pre_pack": [], "build": ["b"] } } ]
                """)).getAsJsonObject();
        JsonObject v1 = JsonParser.parseString("""
                { "format_version": 1, "tooth": "example.com/tool", "version": "1.0.0",
                  "dependencies": { "example.com/a": [["2.16.x"]], "example.com/b": [[">=1.0.0"]] } }
                """).getAsJsonObject();
        JsonObject v2 = JsonParser.parseString("""
                { "format_version": 2, "tooth": "example.com/tool", "version": "1.0.0",
                  "info": { "name": "", "description": "", "author": "", "tags": [] },
                  "prerequisites": { "example.com/a": "1.x" } }
                """).getAsJsonObject();

        List<String> v3Notes = ToothMigrator.droppedFields(v3, ToothCompat.format3(v3.deepCopy()));
        List<String> v1Notes = ToothMigrator.droppedFields(v1, ToothCompat.format3(v1.deepCopy()));
        List<String> v2Notes = ToothMigrator.droppedFields(v2, ToothCompat.format3(v2.deepCopy()));

        assertEquals(1, v3Notes.size());
        assertTrue(v3Notes.get(0).startsWith("variants[0].scripts.build:"));
        assertEquals(1, v1Notes.size());
        assertTrue(v1Notes.get(0), v1Notes.get(0).startsWith("dependencies[\"example.com/a\"]:"));
        assertEquals(1, v2Notes.size());
        assertTrue(v2Notes.get(0).startsWith("prerequisites:"));
    }

    @Test
    public void migrateAsksForAMissingVersion() throws Exception {
        tooth(format3("\"tooth\": \"example.com/a\", \"version\": null, \"variants\": [{\"platform\": \"win-x64\"}]"));
        FakeAsker asker = new FakeAsker("v1", "1.2.0");

        PackageFiles.migrate(directory(), asker, null);

        assertEquals("1.2.0", migrated().version);
        assertEquals(1, asker.warnings.size());
    }

    @Test
    public void escapedTextRendersToItself() {
        for (String s : Arrays.asList("plain", "a {{ b }}", "{% x %}", "x }%} y", "ends }%", "{{x}%}", "a }%%} {{b}}")) {
            assertEquals(s, PackageTemplates.render(ToothTemplates.text(s), new JsonObject()));
        }
    }

    @Test
    public void migrateToothWithAtDependenciesPreservesFakeAndIgnoresUnknown() throws Exception {
        tooth(format3("""
                "tooth": "github.com/test/lib", "version": "1.0.0",
                "variants": [{
                  "platform": "win-x64",
                  "dependencies": {
                    "@library": "*",
                    "@modpack": "*",
                    "@future": "whatever",
                    "@future_num": 42,
                    "@future_obj": { "k": true },
                    "@Modpack": "ignored",
                    "github.com/LiteLDev/minecraft": ">=1.21.0"
                  },
                  "assets": [{ "type": "self", "placements": [{ "type": "file", "src": "a.txt", "dest": "a.txt" }] }]
                }]
                """));
        PackageFiles.migrate(directory(), new FakeAsker(), null);
        String text = new String(Files.readAllBytes(new File(directory(), "lip.toml").toPath()), StandardCharsets.UTF_8);
        assertTrue(text, text.contains("\"@library\" = \"*\""));
        assertTrue(text, text.contains("\"@modpack\" = \"*\""));
        assertFalse(text, text.contains("@future"));
        assertFalse(text, text.contains("@Modpack"));
        PackageDocument.Entry entry = migrated().variants.get("").get(0);
        assertTrue(entry.modpack);
        assertTrue(entry.library);
    }

    @Test
    public void migrateToothWithInvalidFakeDependencyFails() {
        for (String bad : Arrays.asList("\"@library\": \"^1.0.0\"", "\"@modpack\": \"\"", "\"@library\": 123")) {
            String raw = format3("\"tooth\": \"github.com/test/bad\", \"version\": \"1.0.0\", "
                    + "\"variants\": [{\"platform\": \"win-x64\", \"dependencies\": {" + bad + "}}]");
            try {
                ToothCompat.format3(JsonParser.parseString(raw).getAsJsonObject());
                fail("accepted " + bad);
            } catch (IllegalArgumentException expected) {
                // expected
            }
        }
    }
}
