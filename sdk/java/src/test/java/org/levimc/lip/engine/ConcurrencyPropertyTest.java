package org.levimc.lip.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.engine.ConcurrentWorkspace.call;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.FutureTask;

/** INV-WKS-003: concurrent operations end as some serial execution of them does. */
public class ConcurrencyPropertyTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static final String[] NAMES = {"a", "b", "c", "d"};
    private static final String[] BEFORE = {
        "{name:'lib',version:'1.0.0',asset:'lib1'}",
        "{name:'a',version:'1.0.0',asset:'a1',deps:['lib']}",
        "{name:'b',version:'1.0.0',asset:'b1',deps:['lib']}",
        "{name:'c',version:'1.0.0',asset:'c1',dest:'pkgs/shared'}",
        "{name:'d',version:'1.0.0',asset:'d1',dest:'pkgs/shared'}",
    };
    private static final String[] AFTER = {
        "{name:'lib',version:'2.0.0',asset:'lib2'}",
        "{name:'a',version:'2.0.0',asset:'a2',ranges:{'provided.example/lib':'^2.0.0'}}",
        "{name:'b',version:'1.1.0',asset:'b2',ranges:{'provided.example/lib':'^1.0.0'}}",
        "{name:'c',version:'2.0.0',asset:'c2',dest:'pkgs/shared'}",
        "{name:'d',version:'2.0.0',asset:'d2',dest:'pkgs/shared'}",
    };

    private final Map<String, String> serial = new HashMap<>();
    private File cache;

    private ConcurrentWorkspace prepare(List<String> initial) throws Exception {
        ConcurrentWorkspace w = new ConcurrentWorkspace(tmp.newFolder(), cache);
        for (String p : BEFORE) w.offer(p);
        if (!initial.isEmpty()) {
            assertEquals("ok", call(w.open(false), "install", initial, new Cancel()));
        }
        for (String p : AFTER) w.offer(p);
        return w;
    }

    private static String run(Engine e, String op) {
        String[] f = op.split(" ");
        return call(e, f[0], f[1]);
    }

    private static String outcome(ConcurrentWorkspace w, List<String> outcomes) throws Exception {
        assertFalse("journal left", w.journal());
        return outcomes + " " + w.base.state() + " " + w.files(new File(w.ws, "pkgs"));
    }

    private String serially(List<String> initial, List<String> ops) throws Exception {
        String key = initial + " " + ops;
        String known = serial.get(key);
        if (known != null) return known;
        ConcurrentWorkspace w = prepare(initial);
        Engine e = w.open(false);
        List<String> outcomes = new ArrayList<>();
        for (String op : ops) outcomes.add(run(e, op));
        known = outcome(w, outcomes);
        serial.put(key, known);
        return known;
    }

    private boolean matches(List<String> initial, List<String> ops, List<Integer> order, String got) throws Exception {
        if (order.size() == ops.size()) {
            List<String> sequence = new ArrayList<>();
            for (int i : order) sequence.add(ops.get(i));
            String s = serially(initial, sequence);
            int end = s.indexOf(']');
            List<String> codes = Arrays.asList(s.substring(1, end).split(", "));
            String[] byCall = new String[ops.size()];
            for (int i = 0; i < order.size(); i++) byCall[order.get(i)] = codes.get(i);
            return got.equals(Arrays.asList(byCall) + s.substring(end + 1));
        }
        for (int i = 0; i < ops.size(); i++) {
            if (order.contains(i)) continue;
            order.add(i);
            if (matches(initial, ops, order, got)) return true;
            order.remove(order.size() - 1);
        }
        return false;
    }

    @Test
    public void concurrentOperationsAreSerializable() throws Exception {
        // INV-WKS-003, REQ-WKS-007, REQ-WKS-008
        cache = tmp.newFolder("cache");
        for (int seed = 0; seed < 100; seed++) {
            Random r = new Random(seed);
            List<String> initial = new ArrayList<>();
            for (String n : NAMES) if (r.nextInt(3) == 0 && !(n.equals("d") && initial.contains("c"))) initial.add(n);
            int count = 2 + (r.nextInt(8) == 0 ? 2 : r.nextInt(2));
            List<String> ops = new ArrayList<>();
            for (int i = 0; i < count; i++) {
                String n = NAMES[r.nextInt(NAMES.length)];
                String op = initial.contains(n) ? (r.nextBoolean() ? "update" : "uninstall") : "install";
                if (r.nextInt(6) == 0) op = new String[] {"install", "update", "uninstall"}[r.nextInt(3)];
                ops.add(op + " " + n);
            }
            ConcurrentWorkspace w = prepare(initial);
            Engine shared = w.open(true);
            CountDownLatch go = new CountDownLatch(1);
            List<FutureTask<String>> calls = new ArrayList<>();
            for (String op : ops) {
                Engine e = seed % 2 == 0 ? shared : w.open(true);
                calls.add(ConcurrentWorkspace.start(() -> {
                    go.await();
                    return run(e, op);
                }));
            }
            go.countDown();
            List<String> outcomes = new ArrayList<>();
            for (FutureTask<String> f : calls) outcomes.add(ConcurrentWorkspace.await(f));
            String got = outcome(w, outcomes);
            assertTrue("seed " + seed + ": " + initial + " " + ops + " gave " + got,
                    matches(initial, ops, new ArrayList<>(), got));
        }
    }
}
