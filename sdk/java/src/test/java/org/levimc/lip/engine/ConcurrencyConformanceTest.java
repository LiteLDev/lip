package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.engine.ConcurrentWorkspace.flag;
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

import java.io.File;
import java.io.IOException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.TreeSet;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;

/**
 * tests/sdk/conformance/engine/concurrency.json: concurrent operations and parallel fetching
 * (lip-sdk(3), "Concurrent operations"; lip-workspace(7), "Installing and uninstalling").
 * Covers REQ-WKS-006, REQ-WKS-007, REQ-WKS-008 and REQ-WKS-009.
 */
@RunWith(Parameterized.class)
public class ConcurrencyConformanceTest {
    private static final Set<String> CASE_KEYS = new HashSet<>(Arrays.asList("name", "requirements", "concurrent",
            "barrier", "delay", "sharedEngine", "installed", "available", "calls", "expect"));
    private static final Set<String> PKG_KEYS = new HashSet<>(Arrays.asList("name", "version", "deps", "asset", "dest",
            "missing", "badPlace", "hook"));
    private static final Set<String> CALL_KEYS = new HashSet<>(Arrays.asList("op", "requests", "cancel"));
    private static final Set<String> EXPECT_KEYS = new HashSet<>(Arrays.asList("outcomes", "installed", "installedOneOf",
            "sameAsSerial"));

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private final JsonObject c;

    public ConcurrencyConformanceTest(String name, JsonObject c) {
        this.c = c;
    }

    @Parameterized.Parameters(name = "{0}")
    public static Collection<Object[]> cases() {
        List<Object[]> out = new ArrayList<>();
        for (JsonElement e : Conformance.json("engine/concurrency.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            out.add(new Object[] {String.join(" ", strings(c, "requirements")) + " " + c.get("name").getAsString(), c});
        }
        return out;
    }

    private static List<JsonObject> objects(JsonObject o, String key) {
        List<JsonObject> out = new ArrayList<>();
        if (o.has(key)) for (JsonElement e : o.getAsJsonArray(key)) out.add(e.getAsJsonObject());
        return out;
    }

    private static void known(JsonObject o, Set<String> keys) {
        for (String k : o.keySet()) assertTrue("unknown fixture member " + k, keys.contains(k));
    }

    private ConcurrentWorkspace prepare() throws Exception {
        ConcurrentWorkspace w = new ConcurrentWorkspace(tmp.newFolder());
        List<String> before = new ArrayList<>();
        for (JsonObject p : objects(c, "installed")) {
            known(p, PKG_KEYS);
            w.offer(p);
            before.add(p.get("name").getAsString());
        }
        if (!before.isEmpty()) {
            try (Engine e = w.open(false)) {
                assertEquals("ok", ConcurrentWorkspace.call(e, "install", before, new Cancel()));
            }
            w.available.clear();
            w.downloads.clear();
        }
        for (JsonObject p : objects(c, "available")) {
            known(p, PKG_KEYS);
            w.offer(p);
        }
        return w;
    }

    @Test
    public void runsTheCase() throws Exception {
        // REQ-WKS-006, REQ-WKS-007, REQ-WKS-008, REQ-WKS-009: each case names its requirements.
        known(c, CASE_KEYS);
        JsonObject expect = c.getAsJsonObject("expect");
        known(expect, EXPECT_KEYS);
        ConcurrentWorkspace w = prepare();
        List<JsonObject> calls = objects(c, "calls");
        boolean concurrent = flag(c, "concurrent");

        Set<String> barrier = new HashSet<>(strings(c, "barrier")), delay = new HashSet<>(strings(c, "delay"));
        Set<String> arrived = ConcurrentHashMap.newKeySet(), answered = ConcurrentHashMap.newKeySet();
        Set<String> others = new HashSet<>();
        if (!delay.isEmpty()) {
            for (JsonObject p : objects(c, "available")) {
                if (!delay.contains(ConcurrentWorkspace.asset(p))) others.add(ConcurrentWorkspace.asset(p));
            }
        }
        boolean cancels = calls.stream().anyMatch(x -> flag(x, "cancel"));
        CountDownLatch reached = new CountDownLatch(1), release = new CountDownLatch(1), othersDone = new CountDownLatch(1);
        if (others.isEmpty()) othersDone.countDown();
        List<String> gateFailures = Collections.synchronizedList(new ArrayList<>());
        w.gate = (asset, chain) -> {
            if (barrier.contains(asset)) {
                arrived.add(asset);
                if (arrived.containsAll(barrier)) {
                    reached.countDown();
                    if (!cancels) release.countDown();
                }
                try {
                    if (!ConcurrentWorkspace.await(reached)) {
                        gateFailures.add("barrier not reached: " + arrived);
                        throw new IOException("barrier not reached");
                    }
                } catch (InterruptedException e) {
                    throw new IOException(e);
                }
                ConcurrentWorkspace.hold(release, chain);
            }
            if (delay.contains(asset)) {
                try {
                    if (!ConcurrentWorkspace.await(othersDone)) {
                        gateFailures.add("other assets did not answer before " + asset);
                        throw new IOException("delay not over");
                    }
                } catch (InterruptedException e) {
                    throw new IOException(e);
                }
            } else if (others.contains(asset)) {
                answered.add(asset);
                if (answered.containsAll(others)) othersDone.countDown();
            }
        };

        Engine shared = w.open(concurrent);
        CountDownLatch go = new CountDownLatch(1);
        List<Cancel> tokens = new ArrayList<>();
        List<FutureTask<String>> results = new ArrayList<>();
        for (JsonObject call : calls) {
            known(call, CALL_KEYS);
            Engine e = flag(c, "sharedEngine") ? shared : w.open(concurrent);
            Cancel token = new Cancel();
            tokens.add(token);
            results.add(ConcurrentWorkspace.start(() -> {
                go.await();
                return ConcurrentWorkspace.call(e, call.get("op").getAsString(), strings(call, "requests"), token);
            }));
        }
        go.countDown();
        if (cancels) {
            boolean ok = ConcurrentWorkspace.await(reached);
            for (int i = 0; i < calls.size(); i++) if (flag(calls.get(i), "cancel")) tokens.get(i).cancel();
            try {
                assertTrue("barrier not reached: " + arrived, ok);
                for (int i = 0; i < calls.size(); i++) if (flag(calls.get(i), "cancel")) ConcurrentWorkspace.await(results.get(i));
            } finally {
                release.countDown();
            }
        }
        List<String> outcomes = new ArrayList<>();
        for (FutureTask<String> f : results) outcomes.add(ConcurrentWorkspace.await(f));
        Collections.sort(outcomes);
        assertEquals(Collections.emptyList(), gateFailures);

        List<String> want = strings(expect, "outcomes");
        if (flag(expect, "sameAsSerial")) {
            ConcurrentWorkspace serial = prepare();
            JsonObject first = calls.get(0);
            String code = ConcurrentWorkspace.call(serial.open(concurrent), first.get("op").getAsString(),
                    strings(first, "requests").get(0));
            want.replaceAll(o -> o.equals("*") ? code : o);
        }
        Collections.sort(want);
        assertEquals(want, outcomes);

        List<String> installed = w.installed();
        if (expect.has("installedOneOf")) {
            List<List<String>> options = new ArrayList<>();
            for (JsonElement o : expect.getAsJsonArray("installedOneOf")) {
                List<String> l = new ArrayList<>();
                for (JsonElement s : o.getAsJsonArray()) l.add(s.getAsString());
                Collections.sort(l);
                options.add(l);
            }
            assertTrue(installed + " is none of " + options, options.contains(installed));
        } else {
            List<String> l = strings(expect, "installed");
            Collections.sort(l);
            assertEquals(l, installed);
        }
        Set<String> files = new TreeSet<>();
        for (JsonObject p : w.known) {
            if (!installed.contains(p.get("name").getAsString() + "@" + p.get("version").getAsString())) continue;
            String d = ConcurrentWorkspace.dest(p);
            assertTrue(d + " is missing", new File(w.ws, d).isFile());
            if (d.startsWith("pkgs/")) files.add(d);
        }
        Set<String> present = new TreeSet<>();
        w.files(new File(w.ws, "pkgs")).forEach((k, v) -> {
            if (!v.equals("<dir>")) present.add(k);
        });
        assertEquals(files, present);
        assertFalse("journal left", w.journal());
    }
}
