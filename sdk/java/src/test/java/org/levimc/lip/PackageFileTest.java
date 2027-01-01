package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.function.Function;

/** The package file and the state file (protocol/lip-sdk.3.scd, "Lip"). */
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

        @Override
        public String askValid(String question, Function<String, String> validate) {
            return null;
        }

        @Override
        public void note(String note) {
            notes.add(note);
        }
    }

    @Test
    public void parseExposesTheValues() throws Exception {
        PackageFile file = Lip.parsePackageFile(utf8(FILE));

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
        assertEquals(file, Lip.parsePackageFile(file.serialize()));
    }

    @Test
    public void parseFailsWithTheCodeOfTheProblem() {
        // REQ-SDK-001: distinguish invalid TOML from an invalid package.
        assertCode("ERR_TOML_PARSE", () -> Lip.parsePackageFile(utf8("id = ")));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.parsePackageFile(utf8("format = 4\nid = \"x\"\n")));
        assertNull(parseInfo("format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"));
    }

    private static Info parseInfo(String text) {
        try {
            return Lip.parsePackageFile(utf8(text)).info();
        } catch (LipException e) {
            throw new AssertionError(e);
        }
    }

    @Test
    public void readStateOfAWorkspace() throws Exception {
        File workspace = temporary.getRoot();
        assertNull(Lip.readState(workspace));
        File state = new File(workspace, Lip.STATE_FILE_NAME);
        state.getParentFile().mkdirs();
        Files.write(state.toPath(), utf8("{\"format\": 4, \"side\": \"client\", \"platform\": \"linux-x64\","
                + " \"game\": {\"build\": \"1.21.50\"}, \"packages\": []}"));
        StateFile read = Lip.readState(workspace);
        assertEquals("client", read.side());
        assertEquals("1.21.50", read.game().build());
        assertTrue(read.packages().isEmpty());

        Files.write(state.toPath(), utf8("{}"));
        assertCode("ERR_PKG_INVALID_STATE", () -> Lip.readState(workspace));
    }

    @Test
    public void initWritesAndReturnsTheFile() throws Exception {
        File directory = temporary.getRoot();
        PackageFile file = Lip.initPackage(directory, new InitOptions("github.com/a/b"), new Cancel());

        assertEquals("github.com/a/b", file.id());
        assertEquals("0.1.0", file.version());
        assertEquals(file, Lip.parsePackageFile(Files.readAllBytes(new File(directory, "lip.toml").toPath())));
        // REQ-SDK-001: creating a package file over an existing one reports the fallback.
        assertCode("ERR_PKG_OPERATION_FAILED",
                () -> Lip.initPackage(directory, new InitOptions("github.com/a/b"), new Cancel()));
        assertCode("ERR_PKG_INVALID_ARGUMENT",
                () -> Lip.initPackage(temporary.newFolder(), new InitOptions("not a path"), new Cancel()));
    }

    @Test
    public void cancelledTasksChangeNothing() throws Exception {
        File directory = temporary.newFolder();
        Cancel cancel = new Cancel();
        cancel.cancel();
        assertCode("ERR_PKG_TASK_CANCELLED",
                () -> Lip.initPackage(directory, new InitOptions("github.com/a/b"), cancel));
        Files.write(new File(directory, "tooth.json").toPath(), utf8("{}"));
        assertCode("ERR_PKG_TASK_CANCELLED", () -> Lip.migratePackage(directory, new NoAsker(), cancel));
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

        PackageFile file = Lip.migratePackage(directory, asker, new Cancel());

        assertEquals("github.com/a/b", file.id());
        assertFalse(new File(directory, "tooth.json").exists());
        assertFalse(asker.notes.isEmpty());
        assertCode("ERR_PKG_OPERATION_FAILED", () -> Lip.migratePackage(directory, new NoAsker(), new Cancel()));
    }

    @Test
    public void migrateOfNoOrABrokenToothJsonIsAnInvalidPackage() throws Exception {
        File directory = temporary.getRoot();
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.migratePackage(directory, new NoAsker(), new Cancel()));
        Files.write(new File(directory, "tooth.json").toPath(), utf8("[]"));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.migratePackage(directory, new NoAsker(), new Cancel()));
    }

    @Test
    public void rejectsInvalidDependencyEntries() {
        // REQ-PKG-002: the package itself must be rejected, not just the standalone key.
        for (String key : List.of("@library", "@modpack", "minecraft#android")) {
            String invalid = FILE.replace("\"@modpack\" = \"*\"", "\"" + key + "\" = \"^1.0.0\"");
            assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.parsePackageFile(utf8(invalid)));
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
        PackageFile doc = Lip.parsePackageFile(utf8(toml));
        Entry entry = doc.selectEntry("", "server", "win-x64");
        // REQ-PKG-002: ignored keys and markers are not normal dependencies.
        assertTrue(entry != null);
        assertFalse(entry.modpack());
        assertTrue(entry.deps().isEmpty());

        assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.parsePackageFile(utf8(
                "format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                        + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                        + "[variants.\"\".deps]\n\"@library\" = 123\n")));
        assertCode("ERR_PKG_INVALID_PACKAGE", () -> Lip.parsePackageFile(utf8(
                "format = 4\nid = \"github.com/a/b\"\nversion = \"1.0.0\"\n"
                        + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                        + "[variants.\"\".deps]\n\"@modpack\" = true\n")));
    }
}
