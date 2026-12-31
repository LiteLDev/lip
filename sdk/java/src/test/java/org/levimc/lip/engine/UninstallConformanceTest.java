package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.engine.PreparedWorkspace.str;
import static org.levimc.lip.engine.PreparedWorkspace.strings;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.junit.runner.RunWith;
import org.junit.runners.Parameterized;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.LipException;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/**
 * tests/sdk/conformance/engine/uninstall.json: uninstall, local reuse of installed packages and planning
 * (lip-workspace(7), "Valid states", "Operations", "The game"; lip-sdk(3), "Planning").
 * Covers REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005 and INV-SDK-001.
 */
@RunWith(Parameterized.class)
public class UninstallConformanceTest {
    private static final Set<String> CASE_KEYS = new HashSet<>(Arrays.asList("name", "requirements", "side",
            "legacyRoleVariants", "game", "reportedGame", "available", "installed", "operation", "requests", "dryRun",
            "noDependencies", "expect"));
    private static final Set<String> EXPECT_KEYS = new HashSet<>(Arrays.asList("error", "packages", "offline",
            "noNetwork", "queried", "notQueried", "plan", "noAssets", "assetsUsed", "reports", "unordered"));

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private final JsonObject c;

    public UninstallConformanceTest(String name, JsonObject c) {
        this.c = c;
    }

    @Parameterized.Parameters(name = "{0}")
    public static Collection<Object[]> cases() {
        List<Object[]> out = new ArrayList<>();
        for (JsonElement e : Conformance.json("engine/uninstall.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            out.add(new Object[] {String.join(" ", strings(c, "requirements")) + " " + c.get("name").getAsString(), c});
        }
        return out;
    }

    private static boolean flag(JsonObject o, String key) {
        return o.has(key) && o.get(key).getAsBoolean();
    }

    private static List<JsonObject> objects(JsonObject o, String key) {
        List<JsonObject> out = new ArrayList<>();
        if (o.has(key)) for (JsonElement e : o.getAsJsonArray(key)) out.add(e.getAsJsonObject());
        return out;
    }

    private static void known(JsonObject o, Set<String> keys) {
        for (String k : o.keySet()) assertTrue("unknown fixture member " + k, keys.contains(k));
    }

    private static String row(String identity, String version, Object third) {
        return identity + " " + version + " " + third;
    }

    @Test
    public void runsTheCase() throws Exception {
        // REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005, INV-SDK-001: each case names its requirements.
        known(c, CASE_KEYS);
        JsonObject expect = c.getAsJsonObject("expect");
        known(expect, EXPECT_KEYS);
        String op = c.get("operation").getAsString();
        PreparedWorkspace w = new PreparedWorkspace(tmp.getRoot(), str(c, "side", "server"),
                c.has("game") ? str(c, "game", null) : "1.26.60.6");
        if (c.has("reportedGame")) w.reportedGame = str(c, "reportedGame", null);
        w.serveBuilds = op.equals("planSetup");
        w.available.addAll(objects(c, "available"));
        for (JsonObject p : objects(c, "installed")) w.add(p);
        w.writeState();
        JsonObject before = w.state();

        List<String> requests = strings(c, "requests");
        OperationOptions options = new OperationOptions(flag(c, "dryRun"), false, flag(c, "noDependencies"));
        List<PlannedPackage> plan = null;
        LipException error = null;
        List<String> after = new ArrayList<>();
        Set<String> kept = new HashSet<>();
        try (Engine engine = w.open(flag(c, "legacyRoleVariants"))) {
            Cancel cancel = new Cancel();
            try {
                switch (op) {
                    case "install": engine.install(requests, options, cancel); break;
                    case "update": engine.update(requests, options, cancel); break;
                    case "uninstall": engine.uninstall(requests, options, cancel); break;
                    case "plan": plan = engine.plan(requests, false, cancel); break;
                    case "planUpdate": plan = engine.plan(requests, true, cancel); break;
                    case "planSetup":
                        plan = engine.planSetup(new SetupRequest(w.game, w.buildHint(), false, null, requests), cancel).packages();
                        break;
                    default: throw new AssertionError("unknown operation " + op);
                }
            } catch (LipException e) {
                error = e;
            }
            for (InstalledPackage p : engine.packages(new Cancel())) {
                after.add(row(p.identity(), p.version(), p.explicit()));
                kept.add(p.identity());
            }
        }
        JsonObject state = w.state();

        if (expect.has("error")) {
            assertNotNull("expected " + expect.get("error"), error);
            assertEquals(error.toString(), expect.get("error").getAsString(), error.code());
            assertEquals(before, state);
        } else {
            if (error != null) throw error;
            List<String> want = new ArrayList<>();
            for (JsonObject p : objects(expect, "packages")) {
                want.add(row(str(p, "identity", ""), str(p, "version", ""), flag(p, "explicit")));
            }
            if (!op.equals("uninstall") || flag(expect, "unordered")) {
                Collections.sort(want);
                Collections.sort(after);
            }
            assertEquals(want, after);
            for (JsonObject p : objects(c, "installed")) {
                if (!kept.contains(PreparedWorkspace.identity(p))) {
                    assertFalse(PreparedWorkspace.dataFile(p) + " remains", new File(w.ws, PreparedWorkspace.dataFile(p)).exists());
                }
            }
            assertEquals(before.get("game"), state.get("game"));
        }
        if (op.equals("uninstall")) assertEquals("confirmGame or GameProvider.install called", 0, w.gameCalls.get());
        if (flag(expect, "offline")) {
            assertEquals(Collections.emptyList(), w.requests);
            assertEquals(Collections.emptyList(), w.queried);
        }
        if (flag(expect, "noNetwork")) assertEquals(Collections.emptyList(), w.requests);
        for (String q : strings(expect, "queried")) assertTrue(q + " not queried", w.queried.contains(q));
        for (String q : strings(expect, "notQueried")) assertFalse(q + " queried", w.queried.contains(q));
        if (expect.has("plan")) {
            List<String> want = new ArrayList<>(), got = new ArrayList<>();
            for (JsonObject p : objects(expect, "plan")) want.add(row(str(p, "identity", ""), str(p, "version", ""), str(p, "action", "")));
            for (PlannedPackage p : plan) got.add(row(p.identity(), p.version(), p.action()));
            assertEquals(want, got);
        }
        boolean assetRequested = w.requests.stream().anyMatch(u -> u.startsWith(PreparedWorkspace.ASSETS));
        if (flag(expect, "noAssets")) {
            assertFalse("asset requested: " + w.requests, assetRequested);
            assertEquals(0, w.planInstalls.get());
        }
        if (flag(expect, "assetsUsed")) {
            assertTrue("no asset requested", assetRequested);
            assertTrue("planInstall not called", w.planInstalls.get() > 0);
        }
        if (expect.has("reports")) {
            String text = expect.get("reports").getAsString();
            assertTrue("no report of " + text + " in " + w.messages, w.messages.stream().anyMatch(m -> m.contains(text)));
        }
    }
}
