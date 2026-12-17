package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.HostInternals;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.attribute.PosixFilePermission;
import java.nio.file.attribute.PosixFilePermissions;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.Collections;
import java.util.Locale;

/**
 * The files that a package that depends on another writes over the files of that package are overrides
 * (lip-workspace(7), "Installing and uninstalling"; state.json(5), "overrides"). The tests whose names end in
 * {@code _go} are the scenarios of sdk/go/engine/overrides_test.go, step for step.
 */
public class OverridesTest {
    private static final String LIB = "example.com/r/lib", APP = "example.com/r/app";
    private static final String TOP = "example.com/r/top", MID = "example.com/r/mid", BASE = "example.com/r/base";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private Engine engine;
    private final Reporter listener = HostInternals.NOOP_REPORTER;

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        engine = new Engine(ws, new Config(tmp.newFolder("config"), new File(tmp.getRoot(), "cache")), server.client,
                "android-arm64", null);
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    private static String self(String src, String dest) {
        return "assets = [{ type = \"self\", place = [{ src = \"" + src + "\", dest = \"" + dest + "\" }] }]\n";
    }

    private static String deps(String id, String range) {
        return "deps = { \"" + id + "\" = \"" + range + "\" }\n";
    }

    private void pub(String repo, String version, String entry, String... files) throws Exception {
        String[] all = new String[files.length + 2];
        all[0] = "lip.toml";
        all[1] = TestHttps.toml(repo, version, entry);
        System.arraycopy(files, 0, all, 2, files.length);
        server.commit(repo, "v" + version, all);
    }

    private void install(String... s) throws PackageException {
        engine.reporter(listener).installWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private void update(String... s) throws PackageException {
        engine.reporter(listener).updateWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private void uninstall(String... s) throws PackageException {
        engine.reporter(listener).uninstallWithPlan(Arrays.asList(s), new OperationOptions(false, false, false), new Cancel());
    }

    private String read(String path) throws Exception {
        return new String(Files.readAllBytes(new File(ws, path).toPath()), StandardCharsets.UTF_8);
    }

    private void write(String path, String content) throws Exception {
        Files.write(new File(ws, path).toPath(), content.getBytes(StandardCharsets.UTF_8));
    }

    private File overridesDir() {
        return new File(ws, ".lip/overrides");
    }

    /** The members of {@code packages} of the state file whose identity is {@code identity}. */
    private JsonObject locked(String identity) throws Exception {
        JsonObject state = JsonParser.parseString(read(StateFile.PATH)).getAsJsonObject();
        for (JsonElement e : state.getAsJsonArray("packages")) {
            JsonObject p = e.getAsJsonObject();
            String variant = p.get("variant").getAsString();
            String id = p.getAsJsonObject("manifest").get("id").getAsString();
            if ((variant.isEmpty() ? id : id + "#" + variant).equals(identity)) return p;
        }
        fail(identity + " is not installed");
        return null;
    }

    private static String sha256(String s) throws Exception {
        StringBuilder b = new StringBuilder();
        for (byte x : MessageDigest.getInstance("SHA-256").digest(s.getBytes(StandardCharsets.UTF_8))) {
            b.append(String.format(Locale.ROOT, "%02x", x));
        }
        return b.toString();
    }

    @Test
    public void installDependentOverridesFileAndUninstallRestoresOriginalAndPrunesBackup_go() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-default");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "app-override");

        install(LIB);
        assertEquals("lib-default", read("cfg.ini"));

        install(APP);
        assertEquals("app-override", read("cfg.ini"));
        JsonArray overrides = locked(APP).getAsJsonArray("overrides");
        assertNotNull(overrides);
        assertEquals(1, overrides.size());
        JsonObject o = overrides.get(0).getAsJsonObject();
        assertEquals("cfg.ini", o.get("path").getAsString());
        assertEquals(LIB, o.get("owner").getAsString());
        assertEquals("the SHA-256 of the saved copy", sha256("lib-default"), o.get("backup").getAsString());
        assertFalse("written only when true", o.has("executable"));
        assertEquals("lib-default", new String(Files.readAllBytes(new File(overridesDir(), sha256("lib-default")).toPath()),
                StandardCharsets.UTF_8));
        assertTrue("both own the file", locked(LIB).getAsJsonArray("files").toString().contains("cfg.ini"));
        assertTrue(locked(APP).getAsJsonArray("files").toString().contains("cfg.ini"));
        assertNull("the overridden package records nothing", locked(LIB).get("overrides"));

        uninstall(APP);
        assertEquals("lib-default", read("cfg.ini"));
        assertFalse("overrides directory left", overridesDir().exists());

        uninstall(LIB);
        assertFalse("cfg.ini left after uninstalling lib", new File(ws, "cfg.ini").exists());
    }

    @Test
    public void installMultiLayerOverrideStackRestoresLayerByLayer_go() throws Exception {
        pub(BASE, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "base");
        pub(MID, "1.0.0", deps(BASE, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "mid");
        pub(TOP, "1.0.0", deps(MID, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "top");

        install(BASE);
        install(MID);
        install(TOP);
        assertEquals("top", read("cfg.ini"));
        assertEquals(MID, locked(TOP).getAsJsonArray("overrides").get(0).getAsJsonObject().get("owner").getAsString());

        uninstall(TOP);
        assertEquals("mid", read("cfg.ini"));
        uninstall(MID);
        assertEquals("base", read("cfg.ini"));
    }

    @Test
    public void installTransitiveDependencyOverrideSucceedsAndRestores_go() throws Exception {
        pub(BASE, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "base");
        pub(MID, "1.0.0", deps(BASE, "1.0.0"));
        pub(TOP, "1.0.0", deps(MID, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "top");

        install(BASE);
        install(TOP);
        assertEquals("top", read("cfg.ini"));

        uninstall(TOP);
        assertEquals("base", read("cfg.ini"));
    }

    @Test
    public void installOverrideWithPreserveWritesOverDependencyAndKeepsOnUninstall_go() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-default");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("cfg.ini", "cfg.ini") + "preserve = [\"cfg.ini\"]\n", "cfg.ini",
                "app-override");

        install(LIB);
        install(APP);
        assertEquals("app-override", read("cfg.ini"));

        write("cfg.ini", "user-edited");
        uninstall(APP);
        assertEquals("user-edited", read("cfg.ini"));
    }

    @Test
    public void updateOverriddenDependencyReinstallsOverriderWithNewBackup_go() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-v1");
        pub(LIB, "1.1.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-v2");
        pub(APP, "1.0.0", deps(LIB, "^1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "app-override");

        install(LIB + "@1.0.0");
        install(APP);
        assertEquals("app-override", read("cfg.ini"));
        assertEquals(sha256("lib-v1"), locked(APP).getAsJsonArray("overrides").get(0).getAsJsonObject().get("backup").getAsString());

        update(LIB);
        assertEquals("app-override", read("cfg.ini"));
        assertEquals("the new backup", sha256("lib-v2"),
                locked(APP).getAsJsonArray("overrides").get(0).getAsJsonObject().get("backup").getAsString());
        assertEquals("the old backup is pruned", Collections.singletonList(sha256("lib-v2")), Arrays.asList(overridesDir().list()));

        uninstall(APP);
        assertEquals("lib-v2", read("cfg.ini"));
    }

    @Test
    public void installOverrideFailsInPostInstallRollsBackToOriginalFile_go() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-default");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("cfg.ini", "cfg.ini") + "hooks = { post_install = [\"exit 1\"] }\n",
                "cfg.ini", "app-override");

        install(LIB);
        try {
            install(APP);
            fail("install succeeded");
        } catch (PackageException e) {
            assertEquals(e.getMessage(), PackageException.Kind.HOOK_FAILED, e.kind);
        }
        assertEquals("lib-default", read("cfg.ini"));
        assertEquals(1, engine.state().packages().size());
        assertFalse("overrides directory left after the rollback", overridesDir().exists());
    }

    @Test
    public void aPackageThatDoesNotDependOnTheOwnerConflicts() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-default");
        pub(APP, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "app-override");

        install(LIB);
        try {
            install(APP);
            fail("install succeeded");
        } catch (PackageException e) {
            assertEquals(e.getMessage(), PackageException.Kind.CONFLICT, e.kind);
            assertTrue(e.getMessage(), e.getMessage().contains("owned by " + LIB));
        }
        assertEquals("lib-default", read("cfg.ini"));
        assertFalse(overridesDir().exists());
    }

    @Test
    public void packagesThatDependOnEachOtherConflict() throws Exception {
        pub(LIB, "1.0.0", deps(APP, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "lib");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "app");
        try {
            install(APP);
            fail("install succeeded");
        } catch (PackageException e) {
            assertEquals(e.getMessage(), PackageException.Kind.CONFLICT, e.kind);
        }
        assertFalse(new File(ws, "cfg.ini").exists());
    }

    @Test
    public void theExecutableBitOfTheOverriddenFileIsRestored() throws Exception {
        assumeTrue(File.separatorChar == '/');
        pub(LIB, "1.0.0", self("run.sh", "run.sh"), "run.sh", "#!/bin/sh\necho lib\n");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("run.sh", "run.sh"), "run.sh", "#!/bin/sh\necho app\n");

        install(LIB);
        Files.setPosixFilePermissions(new File(ws, "run.sh").toPath(), PosixFilePermissions.fromString("rwxr-xr-x"));
        install(APP);
        assertEquals("#!/bin/sh\necho app\n", read("run.sh"));
        assertTrue(locked(APP).getAsJsonArray("overrides").get(0).getAsJsonObject().get("executable").getAsBoolean());

        uninstall(APP);
        assertEquals("#!/bin/sh\necho lib\n", read("run.sh"));
        assertTrue(Files.getPosixFilePermissions(new File(ws, "run.sh").toPath()).contains(PosixFilePermission.OWNER_EXECUTE));
    }

    @Test
    public void installingBothAtOnceOverridesInInstallationOrder() throws Exception {
        pub(LIB, "1.0.0", self("cfg.ini", "cfg.ini"), "cfg.ini", "lib-default");
        pub(APP, "1.0.0", deps(LIB, "1.0.0") + self("cfg.ini", "cfg.ini"), "cfg.ini", "app-override");

        install(APP);
        assertEquals("app-override", read("cfg.ini"));
        assertEquals(LIB, locked(APP).getAsJsonArray("overrides").get(0).getAsJsonObject().get("owner").getAsString());

        uninstall(APP); // and lib, which nothing needs any more
        assertFalse(new File(ws, "cfg.ini").exists());
        assertFalse(overridesDir().exists());
        assertTrue(engine.state().packages().isEmpty());
    }
}
