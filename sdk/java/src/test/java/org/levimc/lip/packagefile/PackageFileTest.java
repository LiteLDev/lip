package org.levimc.lip.packagefile;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.function.Function;

/** The operations of the module packagefile (prot/lip-sdk.3.scd, "Modules"). */
public class PackageFileTest {
    private static final String FILE = "# the package\n"
            + "format = 4\n"
            + "id = \"github.com/a/b\"\n"
            + "version = \"1.0.0\"\n"
            + "\n"
            + "[info]\n"
            + "name = \"B\" # its name\n"
            + "tags = [\"x\"]\n"
            + "\n"
            + "[[variants.\"\"]]\n"
            + "side = \"server\"\n"
            + "platform = \"win-x64\"\n"
            + "deps = { \"github.com/c/d\" = \"^1.0.0\", \"@modpack\" = \"*\" }\n"
            + "assets = [{ type = \"zip\", urls = [\"https://example.com/b.zip\"], place = [{ src = \"a/\", dest = \"b/\" }] }]\n"
            + "hooks = { post_install = [\"echo\"] }\n";

    @Rule
    public TemporaryFolder temporary = new TemporaryFolder();

    private static byte[] utf8(String s) {
        return s.getBytes(StandardCharsets.UTF_8);
    }

    private static String text(byte[] b) {
        return new String(b, StandardCharsets.UTF_8);
    }

    private static void assertCode(String code, Fallible action) {
        try {
            action.run();
            fail("no " + code);
        } catch (LipException e) {
            assertEquals(e.getMessage(), code, e.code());
        } catch (Exception e) {
            throw new AssertionError(e);
        }
    }

    private interface Fallible {
        void run() throws Exception;
    }

    private static final class NoAsker implements Asker {
        final List<String> notes = new ArrayList<>();

        @java.lang.Override
        public String askValid(String question, Function<String, String> validate) {
            return null;
        }

        @java.lang.Override
        public void note(String note) {
            notes.add(note);
        }
    }

    @Test
    public void parseExposesTheValues() throws Exception {
        PackageFileDocument file = PackageFile.parse(utf8(FILE));

        assertEquals(4, file.format());
        assertEquals("github.com/a/b", file.id());
        assertEquals("1.0.0", file.version());
        assertEquals("B", file.info().name());
        assertEquals(Collections.singletonList("x"), file.info().tags());
        assertEquals(1, file.variants().size());
        assertEquals("", file.variants().get(0).name());
        Entry entry = file.selectEntry("", "server", "win-x64");
        assertTrue(entry.modpack());
        assertEquals(new Dependency("github.com/c/d", "^1.0.0"), entry.deps().get(0));
        Asset asset = entry.assets().get(0);
        assertEquals("zip", asset.type());
        assertEquals(Collections.singletonList(new Place("a/", "b/")), asset.place());
        assertEquals(Collections.singletonList("echo"), entry.hooks().postInstall());
        assertNull(file.selectEntry("", "client", "win-x64"));
        assertNull(file.selectEntry("other", "server", "win-x64"));
        assertEquals(file, PackageFile.parse(file.serialize()));
    }

    @Test
    public void parseFailsWithTheCodeOfTheProblem() {
        assertCode("ERR_TOML_PARSE", () -> PackageFile.parse(utf8("id = ")));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.parse(utf8("format = 4\nid = \"x\"\n")));
        assertNull(parseInfo("format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"));
    }

    private static Info parseInfo(String text) {
        try {
            return PackageFile.parse(utf8(text)).info();
        } catch (LipException e) {
            throw new AssertionError(e);
        }
    }

    @Test
    public void readStateOfAWorkspace() throws Exception {
        File workspace = temporary.getRoot();
        assertNull(PackageFile.readState(workspace));
        File state = new File(workspace, PackageFile.STATE_FILE_NAME);
        state.getParentFile().mkdirs();
        Files.write(state.toPath(), utf8("{\"format\": 4, \"side\": \"client\", \"platform\": \"linux-x64\","
                + " \"game\": {\"build\": \"1.21.50\"}, \"packages\": []}"));
        StateFile read = PackageFile.readState(workspace);
        assertEquals("client", read.side());
        assertEquals("1.21.50", read.game().build());
        assertTrue(read.packages().isEmpty());

        Files.write(state.toPath(), utf8("{}"));
        assertCode("ERR_PKG_INVALID_STATE", () -> PackageFile.readState(workspace));
    }

    @Test
    public void initWritesAndReturnsTheFile() throws Exception {
        File directory = temporary.getRoot();
        PackageFileDocument file = PackageFile.init(directory, new InitOptions("github.com/a/b"), new Cancel());

        assertEquals("github.com/a/b", file.id());
        assertEquals("0.1.0", file.version());
        assertEquals(file, PackageFile.parse(Files.readAllBytes(new File(directory, "lip.toml").toPath())));
        assertCode("ERR_PKG_OPERATION_FAILED",
                () -> PackageFile.init(directory, new InitOptions("github.com/a/b"), new Cancel()));
        assertCode("ERR_PKG_INVALID_ARGUMENT",
                () -> PackageFile.init(temporary.newFolder(), new InitOptions("not a path"), new Cancel()));
    }

    @Test
    public void cancelledTasksChangeNothing() throws Exception {
        File directory = temporary.newFolder();
        Cancel cancel = new Cancel();
        cancel.cancel();
        assertCode("ERR_PKG_TASK_CANCELLED",
                () -> PackageFile.init(directory, new InitOptions("github.com/a/b"), cancel));
        Files.write(new File(directory, "tooth.json").toPath(), utf8("{}"));
        assertCode("ERR_PKG_TASK_CANCELLED", () -> PackageFile.migrate(directory, new NoAsker(), cancel));
        assertFalse(new File(directory, "lip.toml").exists());
        assertTrue(new File(directory, "tooth.json").exists());
    }

    @Test
    public void migrateReturnsTheFileAndTellsTheNotes() throws Exception {
        File directory = temporary.getRoot();
        Files.write(new File(directory, "tooth.json").toPath(), utf8("{\"format_version\": 3,"
                + " \"format_uuid\": \"289f771f-2c9a-4d73-9f3f-8492495a924d\", \"tooth\": \"github.com/a/b\","
                + " \"version\": \"1.0.0\", \"info\": {\"name\": \"B\", \"description\": \"\", \"tags\": [],"
                + " \"avatar_url\": \"\"}, \"variants\": [{\"platform\": \"win-x64\","
                + " \"scripts\": {\"build\": [\"b\"]}}]}"));
        NoAsker asker = new NoAsker();

        PackageFileDocument file = PackageFile.migrate(directory, asker, new Cancel());

        assertEquals("github.com/a/b", file.id());
        assertFalse(new File(directory, "tooth.json").exists());
        assertFalse(asker.notes.isEmpty());
        assertCode("ERR_PKG_OPERATION_FAILED", () -> PackageFile.migrate(directory, new NoAsker(), new Cancel()));
    }

    @Test
    public void migrateOfNoOrABrokenToothJsonIsAnInvalidPackage() throws Exception {
        File directory = temporary.getRoot();
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.migrate(directory, new NoAsker(), new Cancel()));
        Files.write(new File(directory, "tooth.json").toPath(), utf8("[]"));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.migrate(directory, new NoAsker(), new Cancel()));
    }

    @Test
    public void draftKeepsTheTextItDoesNotChange() throws Exception {
        Draft draft = PackageFile.draft(utf8(FILE));
        assertTrue(draft.check().isEmpty());
        assertArrayEquals(utf8(FILE), draft.save());

        draft.set("version", "\"1.1.0\"");
        draft.set("variants.\"\".0.deps.\"github.com/e/f\"", "\">=2.0.0\"");
        String saved = text(draft.save());

        assertTrue(saved, saved.startsWith("# the package\n"));
        assertTrue(saved, saved.contains("name = \"B\" # its name"));
        PackageFileDocument file = PackageFile.parse(utf8(saved));
        assertEquals("1.1.0", file.version());
        assertEquals(">=2.0.0", file.selectEntry("", "server", "win-x64").deps().get(1).range());
    }

    @Test
    public void draftSetsRemovesAndAppends() throws Exception {
        Draft draft = PackageFile.draft(null);
        draft.set("id", "\"github.com/a/b\"");
        draft.set("variants.\"\".1", "{ side = \"client\", platform = \"linux-x64\" }");
        draft.set("variants.\"\".1.preserve.0", "\"saves/**\"");
        draft.set("info.name", "\"B\"");
        draft.set("info.name", null);
        draft.set("info.nothing.here", null);
        assertTrue(draft.check().toString(), draft.check().isEmpty());

        PackageFileDocument file = PackageFile.parse(draft.save());
        assertEquals(2, file.variants().get(0).entries().size());
        assertEquals(Collections.singletonList("saves/**"),
                file.selectEntry("", "client", "linux-x64").preserve());
        assertTrue(file.info() == null || file.info().name() == null);
    }

    @Test
    public void draftChecksEachValueAtItsKey() throws Exception {
        Draft draft = PackageFile.draft(utf8(FILE));
        draft.set("version", "\"v1.0.0\"");
        draft.set("variants.\"\".0.deps.\"github.com/c/d\"", "\"one\"");
        draft.set("variants.\"\".0.deps.\"@other\"", "\"x\"");
        draft.set("variants.\"\".0.assets.0.urls.0", "\"http://example.com\"");

        List<String> keys = new ArrayList<>();
        for (Issue issue : draft.check()) keys.add(issue.key());

        assertEquals(Arrays.asList("version", "variants.\"\".0.deps.\"github.com/c/d\"",
                "variants.\"\".0.assets.0.urls.0"), keys);
    }

    @Test
    public void draftChecksTheFileAsAWhole() throws Exception {
        Draft draft = PackageFile.draft(utf8(FILE));
        draft.set("variants", "[]");
        List<Issue> issues = draft.check();
        assertEquals(1, issues.size());
        assertEquals("", issues.get(0).key());
    }

    @Test
    public void draftKeepsAByteOrderMark() throws Exception {
        byte[] bom = {(byte) 0xEF, (byte) 0xBB, (byte) 0xBF};
        byte[] text = new byte[bom.length + utf8(FILE).length];
        System.arraycopy(bom, 0, text, 0, bom.length);
        System.arraycopy(utf8(FILE), 0, text, bom.length, utf8(FILE).length);
        Draft draft = PackageFile.draft(text);
        draft.set("version", "\"2.0.0\"");
        byte[] saved = draft.save();
        assertArrayEquals(bom, Arrays.copyOf(saved, 3));
    }

    @Test
    public void draftRejectsWhatIsNotAKeyOrAValue() throws Exception {
        Draft draft = PackageFile.draft(utf8(FILE));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("", "1"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("a..b", "1"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("version", "not toml"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("version.x", "1"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("variants.\"\".5", "{}"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("variants.\"\".x", "{}"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("id = 1 #", "\"x\""));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("a = {b = 1} #", "1"));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("version", "\"1.0.0\"\nx = 2"));
        assertCode("ERR_TOML_PARSE", () -> PackageFile.draft(utf8("a = ")));
    }

    @Test
    public void aFailedSetChangesNothing() throws Exception {
        Draft draft = PackageFile.draft(utf8(FILE));
        assertCode("ERR_PKG_INVALID_ARGUMENT", () -> draft.set("variants.new.3.side", "\"server\""));
        assertTrue(draft.check().isEmpty());
        assertArrayEquals(utf8(FILE), draft.save());
    }

    @Test
    public void parseIgnoresUnknownAtDepsWithNonStringValues() throws Exception {
        String toml = "format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + "[variants.\"\".deps]\n"
                + "\"@library\" = \"*\"\n"
                + "\"@future_int\" = 123\n"
                + "\"@future_bool\" = true\n"
                + "\"@future_arr\" = [\"a\", \"b\"]\n"
                + "\"@future_tbl\" = { k = \"v\" }\n"
                + "\"@Modpack\" = 42\n";
        PackageFileDocument doc = PackageFile.parse(utf8(toml));
        Entry entry = doc.selectEntry("", "server", "win-x64");
        assertTrue(entry != null);
        assertFalse(entry.modpack());
        assertTrue(entry.deps().isEmpty());

        assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.parse(utf8(
                "format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                        + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                        + "[variants.\"\".deps]\n\"@library\" = 123\n")));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.parse(utf8(
                "format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                        + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                        + "[variants.\"\".deps]\n\"@modpack\" = true\n")));
    }
}
