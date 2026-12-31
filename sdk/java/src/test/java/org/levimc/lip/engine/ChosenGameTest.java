package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonObject;

import org.junit.Before;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/**
 * REQ-WKS-002: when an operation chooses a game, an installed package satisfies a dependency locally only when that
 * game satisfies its game dependencies (lip-workspace(7), "Installed packages").
 */
public class ChosenGameTest {
    private static final String LIB = "provided.example/lib", APP = "provided.example/app";
    private static final String OLD = "1.26.60", NEW = "1.26.70";

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();
    private PreparedWorkspace w;

    @Before
    public void setUp() {
        w = new PreparedWorkspace(tmp.getRoot(), "server", "1.26.60.6");
        w.serveBuilds = true;
    }

    private static JsonObject pkg(String id, String version, boolean explicit, String... deps) {
        JsonObject p = new JsonObject();
        p.addProperty("id", id);
        p.addProperty("version", version);
        p.addProperty("explicit", explicit);
        p.addProperty("source", "provided");
        JsonObject d = new JsonObject();
        for (int i = 0; i < deps.length; i += 2) d.addProperty(deps[i], deps[i + 1]);
        if (d.size() > 0) p.add("deps", d);
        return p;
    }

    private void installed(String... libDeps) throws Exception {
        w.add(pkg(LIB, "1.0.0", false, libDeps));
        w.add(pkg(APP, "1.0.0", true, LIB, "*"));
        w.writeState();
    }

    private static List<String> rows(List<PlannedPackage> plan) {
        List<String> out = new ArrayList<>();
        for (PlannedPackage p : plan) out.add(p.toString());
        return out;
    }

    private List<String> plan(boolean update, String... requests) throws LipException {
        try (Engine e = w.open(false)) {
            return rows(e.plan(Arrays.asList(requests), update, new Cancel()));
        }
    }

    private List<String> setup(String game, String build) throws LipException {
        try (Engine e = w.open(false)) {
            return rows(e.planSetup(new SetupRequest(game, build, false, null, Collections.<String>emptyList()),
                    new Cancel()).packages());
        }
    }

    private static final List<String> REPLACED = Arrays.asList(
            "replace github.com/LiteLDev/minecraft 1.26.70-patch.3", "replace " + LIB + " 1.1.0");
    private static final List<String> KEPT = Collections.singletonList(
            "replace github.com/LiteLDev/minecraft 1.26.70-patch.3");

    @Test
    public void aGameRequestReplacesADependencyThatDoesNotFit() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        w.available.add(pkg(LIB, "1.2.0", false, "minecraft", OLD));
        w.available.add(pkg(LIB, "1.1.0", false, "minecraft", NEW));
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft", OLD));
        assertEquals(REPLACED, plan(false, "minecraft@" + NEW));
        assertEquals(REPLACED, plan(true, "github.com/LiteLDev/minecraft@" + NEW));
    }

    @Test
    public void aGameRequestReusesADependencyThatFits() throws Exception {
        // REQ-WKS-002
        installed("minecraft", "^1.26.0");
        assertEquals(KEPT, plan(false, "minecraft@" + NEW));
        assertEquals(Collections.emptyList(), w.queried);
    }

    @Test
    public void aGameRequestThatKeepsTheGameReusesADependencyThatFits() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        assertEquals(Collections.emptyList(), plan(false, "minecraft"));
        assertEquals(Collections.emptyList(), plan(false, "minecraft@" + OLD));
        assertEquals(Collections.emptyList(), w.queried);
        assertEquals(Collections.emptyList(), w.requests);
    }

    @Test
    public void aGameRequestFailsWhenNoDependencyFits() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft", OLD));
        try {
            plan(false, "minecraft@" + NEW);
            fail("planned");
        } catch (LipException e) {
            assertEquals(e.getMessage(), ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED, e.code());
        }
    }

    @Test
    public void aGameRequestForAnotherBuildReplacesADependencyOfTheOldBuild() throws Exception {
        // REQ-WKS-002
        installed("minecraft#windows", "*");
        w.available.add(pkg(LIB, "1.1.0", false, "minecraft#linux", "*"));
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft#windows", "*"));
        assertEquals(REPLACED, plan(false, "minecraft#linux@" + NEW));
    }

    @Test
    public void aGameUpdateReplacesADependencyThatDoesNotFitTheNewestGame() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        w.available.add(pkg(LIB, "1.1.0", false, "minecraft", NEW));
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft", OLD));
        assertEquals(REPLACED, plan(true, "minecraft"));
    }

    @Test
    public void aGameUpdateKeepsADependencyThatHasNoReplacement() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft", OLD));
        assertEquals(Collections.emptyList(), plan(true, "minecraft"));
    }

    @Test
    public void aSetupReplacesADependencyThatDoesNotFit() throws Exception {
        // REQ-WKS-002
        installed("minecraft", OLD);
        w.available.add(pkg(LIB, "1.2.0", false, "minecraft", OLD));
        w.available.add(pkg(LIB, "1.1.0", false, "minecraft", NEW));
        w.available.add(pkg(LIB, "1.0.0", false, "minecraft", OLD));
        assertEquals(REPLACED, setup("1.26.70.3", "windows"));
        assertTrue(w.queried.contains(LIB));
    }

    @Test
    public void aSetupReusesADependencyThatFits() throws Exception {
        // REQ-WKS-002
        installed("minecraft", "^1.26.0");
        assertEquals(KEPT, setup("1.26.70.3", "windows"));
        assertFalse(w.queried.contains(LIB));
    }
}
