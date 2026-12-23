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

/** The operations of the module packagefile (protocol/lip-sdk.3.scd, "Modules"). */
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
        // REQ-SDK-001: distinguish invalid TOML from an invalid package.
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
        // REQ-SDK-001: creating a package file over an existing one reports the fallback.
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
    public void rejectsInvalidDependencyEntries() {
        // REQ-PKG-002: the package itself must be rejected, not just the standalone key.
        for (String key : List.of("@library", "@modpack", "minecraft#android")) {
            String invalid = FILE.replace("\"@modpack\" = \"*\"", "\"" + key + "\" = \"^1.0.0\"");
            assertCode("ERR_PKG_INVALID_PACKAGE", () -> PackageFile.parse(utf8(invalid)));
        }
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
        // REQ-PKG-002: ignored keys and markers are not normal dependencies.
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
