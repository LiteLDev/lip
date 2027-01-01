package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;
import static org.junit.Assume.assumeTrue;

import org.junit.After;
import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Environment;
import org.levimc.lip.Host;
import org.levimc.lip.InstalledPackage;
import org.levimc.lip.LipException;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.PlannedPackage;
import org.levimc.lip.Profile;
import org.levimc.lip.Reporter;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/**
 * The role variants of client workspaces (lip-workspace(7), "Role variants"), the changes of a plan (lip-sdk(3),
 * {@code PlannedPackage}) and the installed packages with their display members (lip-sdk(3), {@code InstalledPackage}).
 */
public class RoleVariantsTest {
    private static final String LIB = "example.com/r/lib", MOD = "example.com/r/mod", OLD = "example.com/r/old";
    private static final String UUID = "289f771f-2c9a-4d73-9f3f-8492495a924d";
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private TestHttps server;
    private File ws;
    private Engine engine;
    private final List<String> log = Collections.synchronizedList(new ArrayList<>());
    private final Reporter reporter = TestReporter.to(log);

    @Before
    public void setUp() throws Exception {
        assumeTrue(TestHttps.hasGit());
        server = new TestHttps(tmp.newFolder("server"));
        ws = tmp.newFolder("ws");
        engine = new Engines(new Host(new Environment("lip", "test", new File(tmp.getRoot(), "cache"), server.client),
                new Profile("client", "android-arm64", true, null, false))).of(ws);
        server.commit(LIB, "v1.0.0", "lip.toml", "format = 4\nid = \"" + LIB + "\"\nversion = \"1.0.0\"\n"
                + "[info]\nname = \"Lib\"\ndescription = \"A library\"\nlogo = \"https://example.com/lib.png\"\ntags = [\"a\", \"b\"]\n"
                + "[[variants.\"\"]]\nside = \"client\"\nplatform = \"android-arm64\"\n"
                + "assets = [{ type = \"self\", place = [{ src = \"lib.txt\", dest = \"lib.txt\" }] }]\n", "lib.txt", "lib");
        server.commit(MOD, "v1.0.0", "tooth.json", tooth(MOD, "1.0.0", "\"" + LIB + "#client\": \">=1.0.0\"", "mod.txt"),
                "mod.txt", "mod");
        // OLD 1.0.0 is a tooth.json with its client build in "client"; 2.0.0 is a lip.toml.
        String t = tooth(OLD, "1.0.0", "", "server.txt");
        t = t.substring(0, t.length() - 2) + ", {\"label\": \"client\", \"platform\": \"\", \"assets\": [{\"type\": \"self\","
                + " \"placements\": [{\"type\": \"file\", \"src\": \"old.txt\", \"dest\": \"old.txt\"}]}]}]}";
        server.commit(OLD, "v1.0.0", "tooth.json", t, "old.txt", "1", "server.txt", "s");
        server.commit(OLD, "v2.0.0", "lip.toml", TestHttps.toml(OLD, "2.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"old.txt\", dest = \"old.txt\" }] }]"), "old.txt", "2");
    }

    @After
    public void tearDown() throws Exception {
        if (server != null) server.close();
    }

    /** A format 3 tooth.json with one variant of the default label, which places {@code file}. */
    private static String tooth(String id, String version, String deps, String file) {
        return "{\"format_version\": 3, \"format_uuid\": \"" + UUID + "\", \"tooth\": \"" + id + "\", \"version\": \""
                + version + "\", \"info\": {\"name\": \"N\", \"description\": \"D\", \"tags\": [],"
                + " \"avatar_url\": \"https://example.com/a.png\"}, \"variants\": [{\"platform\": \"\", \"dependencies\": {"
                + deps + "}, \"assets\": [{\"type\": \"self\", \"placements\": [{\"type\": \"file\", \"src\": \"" + file
                + "\", \"dest\": \"" + file + "\"}]}]}]}";
    }

    private Engine.Plan install(String... args) throws LipException {
        return engine.reporter(reporter).installWithPlan(Arrays.asList(args), new OperationOptions(false, false, false), new Cancel());
    }

    private static List<String> changes(Engine.Plan plan) {
        List<String> out = new ArrayList<>();
        for (PlannedPackage p : plan.packages()) out.add(p + (p.fromToothJson() ? " tooth" : ""));
        return out;
    }

    private InstalledRecord installed(String identity) throws org.levimc.lip.LipException {
        for (InstalledRecord p : engine.state().packages()) if (p.identity().equals(identity)) return p;
        return null;
    }

    @Test
    public void aClientDependencyOfAToothJsonIsSatisfiedByThePackageFile() throws Exception {
        Engine.Plan dry = engine.reporter(reporter).plan(Engine.Action.INSTALL, Collections.singletonList(MOD),
                new OperationOptions(false, false, false), new Cancel());
        assertEquals(Arrays.asList("install " + LIB + " 1.0.0", "install " + MOD + " 1.0.0 tooth"), changes(dry));
        assertFalse(new File(ws, "mod.txt").exists());
        assertEquals(dry.packages().toString(), engine.reporter(reporter).plan(Collections.singletonList(MOD), false, new Cancel()).toString());
        Engine.Plan plan = install(MOD);
        assertEquals(changes(dry), changes(plan));
        assertTrue(new File(ws, "lib.txt").exists());
        InstalledRecord lib = installed(LIB), mod = installed(MOD);
        assertFalse(lib.explicit());
        assertFalse(lib.fromToothJson());
        assertEquals("lip.toml", lib.manifest().get(Resolver.READ_FROM).getAsString());
        assertEquals("tooth.json", mod.manifest().get(Resolver.READ_FROM).getAsString());
        assertTrue(mod.fromToothJson());
        // The display members of lip-sdk(3).
        assertEquals("Lib", lib.shown().name());
        assertEquals("A library", lib.shown().description());
        assertEquals("https://example.com/lib.png", lib.shown().logo());
        assertEquals(Arrays.asList("a", "b"), lib.shown().tags());
        assertEquals("https://example.com/a.png", mod.shown().logo());
        assertEquals(Collections.emptyList(), mod.shown().tags());
        assertEquals(LIB, lib.source());
        assertEquals(LIB, lib.shown().ref());
        // Only the explicit installation changes: a mark.
        assertEquals(Collections.singletonList("mark " + LIB + " 1.0.0"), changes(install(LIB)));
        assertTrue(installed(LIB).explicit());
    }

    @Test
    public void withoutTheRoleVariantsTheClientDependencyIsLiteral() throws Exception {
        engine.legacyRoleVariants(false);
        try {
            install(MOD);
            fail();
        } catch (PackageException e) {
            assertTrue(e.getMessage(), e.getMessage().contains("client"));
        }
        assertFalse(new File(ws, ".lip/state.json").exists());
    }

    @Test
    public void aPackageFileReplacesTheInstalledClientBuild() throws Exception {
        install(OLD + "#client@1.0.0");
        assertEquals("1", new String(java.nio.file.Files.readAllBytes(new File(ws, "old.txt").toPath()), "UTF-8"));
        assertTrue(installed(OLD + "#client").fromToothJson());
        Engine.Plan plan = install(OLD);
        assertEquals(Arrays.asList("uninstall " + OLD + "#client 1.0.0 tooth", "install " + OLD + " 2.0.0"), changes(plan));
        assertNull(installed(OLD + "#client"));
        assertTrue(installed(OLD).explicit());
        assertEquals("2", new String(java.nio.file.Files.readAllBytes(new File(ws, "old.txt").toPath()), "UTF-8"));
    }

    @Test
    public void aToothJsonWithAClientBuildDoesNotReplaceThePackageFileByItsDefaultVariant() throws Exception {
        install(OLD);
        try {
            engine.reporter(reporter).update(Collections.singletonList(OLD + "@1.0.0"), new OperationOptions(false, false, false), new Cancel());
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.INVALID_ARGUMENT, e.kind);
            assertEquals(PackageException.RoleFailure.CLIENT_BUILD_IN_ROLE_VARIANT, e.roleFailure);
            assertTrue(e.getMessage(), e.getMessage().contains("Request " + OLD + "#client"));
        }
        // The request of the client build replaces the package file in place.
        Engine.Plan plan = install(OLD + "#client@1.0.0");
        assertEquals(Arrays.asList("uninstall " + OLD + " 2.0.0", "install " + OLD + "#client 1.0.0 tooth"), changes(plan));
        assertEquals(1, engine.packages(new Cancel()).size());
        assertTrue(installed(OLD + "#client").explicit());
    }

    @Test
    public void bothBuildsOfOnePackageAreNoState() throws Exception {
        try {
            install(OLD + "#client@1.0.0", OLD + "@2.0.0");
            fail();
        } catch (PackageException e) {
            assertTrue(e.getMessage(), e.getMessage().contains("two builds of one package"));
            assertEquals(PackageException.RoleFailure.ROLE_BUILD_CLASH, e.roleFailure);
            assertEquals("ERR_PKG_ROLE_BUILD_CLASH", e.code());
        }
        assertFalse(new File(ws, ".lip/state.json").exists());
    }

    @Test
    public void aRequestOfAClientVariantThatTheReleasesDoNotHave() throws Exception {
        try {
            install(LIB + "#client");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.RoleFailure.CLIENT_VARIANT_NOT_IN_PACKAGE_FILE, e.roleFailure);
            assertTrue(e.getMessage(), e.getMessage().contains("request " + LIB + " instead"));
        }
        try {
            install(MOD + "#client");
            fail();
        } catch (PackageException e) {
            assertEquals(PackageException.RoleFailure.CLIENT_VARIANT_NOT_IN_TOOTH_JSON, e.roleFailure);
        }
        engine.legacyRoleVariants(false);
        try {
            install(LIB + "#client");
            fail();
        } catch (PackageException e) {
            assertNull(e.roleFailure);
        }
    }

    @Test
    public void aServerWorkspaceTakesRoleVariantsLiterally() throws Exception {
        engine.side("server");
        try {
            install(MOD);
            fail();
        } catch (PackageException e) {
            assertTrue(e.getMessage(), e.getMessage().contains(LIB));
        }
        assertFalse(new File(ws, "lib.txt").exists());
    }

    private void forgetOrigins() throws Exception {
        java.nio.file.Path f = new File(ws, ".lip/state.json").toPath();
        com.google.gson.JsonObject state = com.google.gson.JsonParser.parseString(
                new String(java.nio.file.Files.readAllBytes(f), "UTF-8")).getAsJsonObject();
        for (com.google.gson.JsonElement p : state.getAsJsonArray("packages")) {
            p.getAsJsonObject().getAsJsonObject("manifest").remove(Resolver.READ_FROM);
        }
        java.nio.file.Files.write(f, state.toString().getBytes("UTF-8"));
        server.requests.clear();
    }

    @Test
    public void uninstallReadsNoOriginThatDecidesNothing() throws Exception {
        // REQ-WKS-003
        install(MOD);
        install(OLD);
        forgetOrigins();
        engine.reporter(reporter).uninstall(Collections.singletonList(OLD), new OperationOptions(false, false, false), new Cancel());
        assertEquals(Collections.emptyList(), server.requests);
        assertTrue(installed(LIB) != null);
        assertFalse(installed(MOD).manifest().has(Resolver.READ_FROM));

        engine.reporter(reporter).uninstall(Collections.singletonList(MOD), new OperationOptions(false, false, false), new Cancel());
        assertEquals(Collections.emptyList(), server.requests);
        assertTrue(engine.packages(new Cancel()).isEmpty());
    }

    @Test
    public void uninstallReadsTheOriginsWhenTwoPackagesCouldSatisfy() throws Exception {
        // REQ-WKS-003
        install(LIB);
        install(MOD);
        server.commit(LIB, "v1.1.0", "lip.toml", TestHttps.toml(LIB, "1.1.0", "").replace("variants.\"\"", "variants.client"),
                "lib.txt", "x");
        engine.legacyRoleVariants(false);
        install(LIB + "#client@1.1.0");
        install(OLD);
        engine.legacyRoleVariants(true);
        forgetOrigins();
        engine.reporter(reporter).uninstall(Arrays.asList(OLD, LIB + "#client"), new OperationOptions(false, false, false), new Cancel());
        assertTrue(installed(MOD).fromToothJson());
        assertTrue(installed(MOD).fromToothJson());
        assertEquals("lip.toml", installed(LIB).manifest().get(Resolver.READ_FROM).getAsString());
        assertNull(installed(LIB + "#client"));
    }
}
