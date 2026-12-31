package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.JsonSame;

import java.nio.charset.StandardCharsets;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Deque;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

/** INV-WKS-002: an uninstall decided from recorded state keeps the reachable records unchanged and in order. */
public class UninstallPropertyTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static final String[] SOURCES = {"git", "git", "git", "provided", "url", "local", "store"};

    @Test
    public void uninstallKeepsReachableRecordsUnchanged() throws Exception {
        // INV-WKS-002, REQ-WKS-003
        for (int seed = 0; seed < 120; seed++) trial(seed);
    }

    private void trial(int seed) throws Exception {
        Random r = new Random(seed);
        PreparedWorkspace w = new PreparedWorkspace(tmp.newFolder(), "server", "1.26.60.6");
        int n = 2 + r.nextInt(10);
        String[] ids = new String[n], sources = new String[n];
        boolean[] explicit = new boolean[n];
        List<List<Integer>> deps = new ArrayList<>();
        List<JsonObject> pkgs = new ArrayList<>();
        for (int i = 0; i < n; i++) {
            sources[i] = SOURCES[r.nextInt(SOURCES.length)];
            ids[i] = (sources[i].equals("provided") ? "provided.example/p" : "example.com/p") + i;
            explicit[i] = i == n - 1 || r.nextInt(3) == 0;
            JsonObject p = new JsonObject();
            p.addProperty("id", ids[i]);
            p.addProperty("version", "1." + r.nextInt(5) + ".0");
            p.addProperty("explicit", explicit[i]);
            p.addProperty("source", sources[i]);
            JsonObject d = new JsonObject();
            List<Integer> edges = new ArrayList<>();
            for (int j = 0; j < i; j++) {
                if (r.nextInt(4) == 0) {
                    edges.add(j);
                    d.addProperty(ids[j], r.nextBoolean() ? "*" : "^1.0.0");
                }
            }
            if (r.nextBoolean()) d.addProperty("minecraft", r.nextBoolean() ? "^1.26.0" : "^1.20.0");
            deps.add(edges);
            if (d.size() > 0) p.add("deps", d);
            if (r.nextInt(4) == 0) p.addProperty("hook", "echo " + i);
            if (sources[i].equals("git")) {
                String commit = PreparedWorkspace.sha256(ids[i].getBytes(StandardCharsets.UTF_8)).substring(0, 40);
                p.addProperty("commit", commit);
                switch (r.nextInt(5)) {
                    case 0: p.addProperty("ref", ids[i] + "@" + p.get("version").getAsString()); break;
                    case 1: p.addProperty("ref", ids[i] + "@branch:main"); break;
                    case 2: p.addProperty("ref", ids[i] + "@tag:stable"); break;
                    case 3: p.addProperty("ref", ids[i] + "@rev:" + commit); break;
                    default: break;
                }
            }
            pkgs.add(p);
        }

        List<Integer> order = new ArrayList<>();
        for (int i = 0; i < n; i++) order.add(i);
        Collections.shuffle(order, r);
        JsonObject[] records = new JsonObject[n];
        for (int i : order) {
            JsonObject rec = w.add(pkgs.get(i));
            if (r.nextBoolean()) {
                JsonObject info = new JsonObject();
                info.addProperty("name", "Package " + i);
                rec.getAsJsonObject("manifest").add("info", info);
            }
            if (pkgs.get(i).has("hook")) rec.addProperty("hooks_confirmed", PreparedWorkspace.sha256(new byte[] {(byte) i}));
            if (r.nextInt(4) == 0) {
                JsonObject data = new JsonObject(), inner = new JsonObject();
                inner.addProperty("k", "v" + i);
                data.add("mcpack", inner);
                rec.add("asset_data", data);
            }
            records[i] = rec.deepCopy();
        }
        w.writeState();

        List<Integer> roots = new ArrayList<>();
        for (int i = 0; i < n; i++) if (explicit[i]) roots.add(i);
        Collections.shuffle(roots, r);
        Set<Integer> removed = new HashSet<>(roots.subList(0, 1 + r.nextInt(roots.size())));

        Set<Integer> kept = new HashSet<>();
        Deque<Integer> todo = new ArrayDeque<>();
        for (int i : roots) if (!removed.contains(i) && kept.add(i)) todo.add(i);
        while (!todo.isEmpty()) for (int j : deps.get(todo.pop())) if (kept.add(j)) todo.add(j);

        JsonArray want = new JsonArray();
        for (int i : order) {
            if (!kept.contains(i)) continue;
            if (removed.contains(i)) records[i].addProperty("explicit", false);
            want.add(records[i]);
        }
        List<String> requests = new ArrayList<>();
        for (int i : removed) requests.add(ids[i]);
        try (Engine engine = w.open(false)) {
            engine.uninstall(requests, new OperationOptions(false, false, false), new Cancel());
        } catch (Exception e) {
            throw new AssertionError("seed " + seed + ": " + e, e);
        }
        JsonArray got = w.state().getAsJsonArray("packages");
        assertTrue("seed " + seed + ": want " + want + " but got " + got, JsonSame.same(want, got));
        assertEquals("seed " + seed, Collections.emptyList(), w.requests);
        assertEquals("seed " + seed, Collections.emptyList(), w.queried);
    }
}
