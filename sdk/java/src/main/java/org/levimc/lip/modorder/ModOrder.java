package org.levimc.lip.modorder;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.packagefile.Dependency;
import org.levimc.lip.packagefile.Entry;
import org.levimc.lip.packagefile.PackageFile;
import org.levimc.lip.packagefile.StateFile;
import org.levimc.lip.packagefile.StatePackage;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.NoSuchFileException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.BitSet;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** Operations of the module {@code modorder} (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd). */
public final class ModOrder {
    static final String FILE_NAME = ".load_order.json";
    static final int FORMAT_VERSION = 1;
    static final String LEGACY_ORDER_FILE_NAME = "mods_load_order.json";
    static final String LEGACY_CONFIG_FILE_NAME = "mods_config.json";
    static final String LEGACY_MIGRATED_CONFIG_FILE_NAME = "mods_config.json.migrated";

    private static final String MODS_PREFIX = "mods/";
    private static final String BARE_PREFIX = "github.com/LiteLDev/";

    private ModOrder() {
    }

    static List<String> folders(File modsDir) throws IOException {
        if (!modsDir.exists()) return null;
        File[] children = modsDir.listFiles();
        if (children == null) throw new IOException("cannot list " + modsDir);
        List<String> out = new ArrayList<>();
        for (File c : children) {
            if (c.isDirectory() && !c.getName().startsWith(".")) out.add(c.getName());
        }
        return out;
    }

    public static List<String> compute(File instance, List<String> preferred, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            return compute(instance, preferred);
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        }
    }

    private static List<String> compute(File instanceDir, List<String> preferred) throws IOException {
        List<String> folders = folders(new File(instanceDir, "mods"));
        if (folders == null) return null;
        return order(folders, readState(instanceDir), preferred);
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }

    private static StateFile readState(File instanceDir) {
        try {
            return PackageFile.readState(instanceDir);
        } catch (LipException | RuntimeException e) {
            return null;
        }
    }

    static List<String> order(List<String> folders, StateFile state, List<String> preferred) {
        List<StatePackage> packages = state == null
                ? Collections.<StatePackage>emptyList() : state.packages();

        Map<String, Integer> owner = new HashMap<>();
        for (int i = 0; i < packages.size(); i++) {
            for (String f : packages.get(i).files()) {
                if (!f.startsWith(MODS_PREFIX)) continue;
                String rest = f.substring(MODS_PREFIX.length());
                int slash = rest.indexOf('/');
                String folder = slash < 0 ? rest : rest.substring(0, slash);
                if (!folder.isEmpty()) owner.putIfAbsent(fold(folder), i);
            }
        }
        List<Node> nodes = new ArrayList<>();
        for (String f : folders) {
            Integer p = owner.get(fold(f));
            nodes.add(new Node(f, p == null ? -1 : p));
        }
        preferredOrder(nodes, preferred);

        Map<String, List<Integer>> byId = new HashMap<>();
        for (int i = 0; i < packages.size(); i++) {
            byId.computeIfAbsent(fold(packages.get(i).manifest().id()), k -> new ArrayList<>()).add(i);
        }
        int n = packages.size();
        List<List<Integer>> direct = new ArrayList<>();
        for (StatePackage p : packages) {
            List<Integer> deps = new ArrayList<>();
            Entry e = p.manifest().selectEntry(p.variant(), state.side(), state.platform());
            if (e != null) {
                for (Dependency dep : e.deps()) {
                    String key = dep.key();
                    if (key.startsWith("@")) continue;
                    List<Integer> to = byId.get(dependencyId(key));
                    if (to != null) deps.addAll(to);
                }
            }
            direct.add(deps);
        }
        BitSet[] reach = new BitSet[n];
        for (int p = 0; p < n; p++) {
            BitSet seen = new BitSet(n);
            List<Integer> stack = new ArrayList<>(direct.get(p));
            while (!stack.isEmpty()) {
                int q = stack.remove(stack.size() - 1);
                if (seen.get(q)) continue;
                seen.set(q);
                stack.addAll(direct.get(q));
            }
            reach[p] = seen;
        }

        int count = nodes.size();
        BitSet[] after = new BitSet[count];
        for (int i = 0; i < count; i++) {
            after[i] = new BitSet(count);
            int p = nodes.get(i).pkg;
            if (p < 0) continue;
            for (int j = 0; j < count; j++) {
                int q = nodes.get(j).pkg;
                if (q >= 0 && q != p && reach[p].get(q)) after[i].set(j);
            }
        }
        for (int k = 0; k < count; k++) {
            for (int i = 0; i < count; i++) {
                if (after[i].get(k)) after[i].or(after[k]);
            }
        }
        int[] group = new int[count];
        for (int i = 0; i < count; i++) {
            group[i] = i;
            for (int j = 0; j < i; j++) {
                if (after[i].get(j) && after[j].get(i)) {
                    group[i] = group[j];
                    break;
                }
            }
        }

        BitSet left = new BitSet(count);
        left.set(0, count);
        List<String> out = new ArrayList<>(count);
        while (!left.isEmpty()) {
            int taken = -1;
            for (int g = left.nextSetBit(0); g >= 0 && taken < 0; g = left.nextSetBit(g + 1)) {
                if (group[g] != g) continue;
                boolean ready = true;
                for (int i = left.nextSetBit(0); i >= 0 && ready; i = left.nextSetBit(i + 1)) {
                    if (group[i] != g) continue;
                    for (int j = after[i].nextSetBit(0); j >= 0; j = after[i].nextSetBit(j + 1)) {
                        if (left.get(j) && group[j] != g) {
                            ready = false;
                            break;
                        }
                    }
                }
                if (ready) taken = g;
            }
            if (taken < 0) throw new IllegalStateException("no group is ready");
            for (int i = left.nextSetBit(0); i >= 0; i = left.nextSetBit(i + 1)) {
                if (group[i] == taken) {
                    out.add(nodes.get(i).folder);
                    left.clear(i);
                }
            }
        }
        return out;
    }

    private static final class Node {
        final String folder;
        final int pkg;

        Node(String folder, int pkg) {
            this.folder = folder;
            this.pkg = pkg;
        }
    }

    private static void preferredOrder(List<Node> nodes, List<String> preferred) {
        Map<String, Integer> place = new HashMap<>();
        if (preferred != null) {
            for (int i = 0; i < preferred.size(); i++) {
                String name = preferred.get(i);
                if (name != null) place.putIfAbsent(name, i);
            }
        }
        nodes.sort((a, b) -> {
            Integer pa = place.get(a.folder), pb = place.get(b.folder);
            if (pa != null && pb != null) return Integer.compare(pa, pb);
            if (pa != null) return -1;
            if (pb != null) return 1;
            int c = fold(a.folder).compareTo(fold(b.folder));
            return c != 0 ? c : a.folder.compareTo(b.folder);
        });
    }

    private static String dependencyId(String key) {
        int hash = key.indexOf('#');
        String location = hash < 0 ? key : key.substring(0, hash);
        if (location.indexOf('/') < 0) location = BARE_PREFIX + location;
        return fold(location);
    }

    static String fold(String s) {
        StringBuilder b = null;
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c >= 'A' && c <= 'Z') {
                if (b == null) b = new StringBuilder(s);
                b.setCharAt(i, (char) (c + ('a' - 'A')));
            }
        }
        return b == null ? s : b.toString();
    }

    static byte[] content(List<String> order) {
        JsonObject o = new JsonObject();
        o.addProperty("format_version", FORMAT_VERSION);
        JsonArray a = new JsonArray();
        for (String name : order) a.add(name);
        o.add("order", a);
        String text = new GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create().toJson(o) + "\n";
        return text.getBytes(StandardCharsets.UTF_8);
    }

    public static void write(File instance, List<String> preferred, Cancel cancel) throws LipException {
        List<String> order = compute(instance, preferred, cancel);
        if (order == null) return;
        File file = new File(new File(instance, "mods"), FILE_NAME);
        byte[] data = content(order);
        try {
            if (Arrays.equals(Files.readAllBytes(file.toPath()), data)) return;
        } catch (NoSuchFileException e) {
        } catch (IOException e) {
        }
        try {
            TextFormats.writeAtomically(file, data);
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        }
    }

    static List<String> loadOrder(List<String> folders, byte[] file) {
        List<String> sorted = new ArrayList<>(folders);
        Collections.sort(sorted);
        if (file == null) return sorted;
        JsonArray items;
        try {
            JsonElement v = TextFormats.parseJson(file);
            if (!v.isJsonObject()) return sorted;
            JsonElement order = v.getAsJsonObject().get("order");
            if (order == null || !order.isJsonArray()) return sorted;
            items = order.getAsJsonArray();
        } catch (IllegalArgumentException e) {
            return sorted;
        }
        boolean[] taken = new boolean[sorted.size()];
        List<String> out = new ArrayList<>(sorted.size());
        for (JsonElement item : items) {
            String name = string(item);
            if (name == null) continue;
            for (int i = 0; i < sorted.size(); i++) {
                if (!taken[i] && sorted.get(i).equalsIgnoreCase(name)) {
                    taken[i] = true;
                    out.add(sorted.get(i));
                    break;
                }
            }
        }
        for (int i = 0; i < sorted.size(); i++) if (!taken[i]) out.add(sorted.get(i));
        return out;
    }

    public static List<String> load(File instance, Cancel cancel) throws LipException {
        checkCancel(cancel);
        File modsDir = new File(instance, "mods");
        List<String> folders;
        try {
            folders = folders(modsDir);
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        }
        if (folders == null) return null;
        byte[] data;
        try {
            data = Files.readAllBytes(new File(modsDir, FILE_NAME).toPath());
        } catch (IOException e) {
            data = null;
        }
        return loadOrder(folders, data);
    }

    public static List<String> legacyPreferred(File modsDirectory) {
        Map<String, byte[]> files = new LinkedHashMap<>();
        for (String name : new String[] {LEGACY_ORDER_FILE_NAME, LEGACY_MIGRATED_CONFIG_FILE_NAME, LEGACY_CONFIG_FILE_NAME}) {
            File f = new File(modsDirectory, name);
            try {
                files.put(name, Files.readAllBytes(f.toPath()));
            } catch (NoSuchFileException e) {
            } catch (IOException e) {
                if (name.equals(LEGACY_ORDER_FILE_NAME) && f.exists()) files.put(name, new byte[0]);
            }
        }
        return legacyPreferredFrom(files);
    }

    static List<String> legacyPreferredFrom(Map<String, byte[]> files) {
        byte[] order = files.get(LEGACY_ORDER_FILE_NAME);
        if (order != null) {
            List<String> out = new ArrayList<>();
            JsonArray items = array(order);
            if (items == null) return out;
            for (JsonElement item : items) {
                String name = string(item);
                if (name != null) out.add(name);
            }
            return out;
        }
        for (String name : new String[] {LEGACY_MIGRATED_CONFIG_FILE_NAME, LEGACY_CONFIG_FILE_NAME}) {
            byte[] data = files.get(name);
            if (data == null) continue;
            List<String> out = legacyConfigOrder(data);
            if (!out.isEmpty()) return out;
        }
        return new ArrayList<>();
    }

    private static List<String> legacyConfigOrder(byte[] data) {
        List<String> names = new ArrayList<>();
        JsonArray items = array(data);
        if (items == null) return names;
        Map<String, Double> orderOf = new HashMap<>();
        for (JsonElement item : items) {
            if (!item.isJsonObject()) continue;
            JsonObject o = item.getAsJsonObject();
            String name = string(o.get("name"));
            JsonElement order = o.get("order");
            if (name == null || order == null || !order.isJsonPrimitive() || !order.getAsJsonPrimitive().isNumber()) continue;
            double value = order.getAsBigDecimal().doubleValue();
            if (!orderOf.containsKey(name)) names.add(name);
            orderOf.put(name, (value < 0 ? Math.ceil(value) : Math.floor(value)) + 0.0);
        }
        names.sort((a, b) -> Double.compare(orderOf.get(a), orderOf.get(b)));
        return names;
    }

    private static JsonArray array(byte[] data) {
        try {
            JsonElement v = TextFormats.parseJson(data);
            return v.isJsonArray() ? v.getAsJsonArray() : null;
        } catch (IllegalArgumentException e) {
            return null;
        }
    }

    private static String string(JsonElement e) {
        if (e == null || !e.isJsonPrimitive()) return null;
        JsonPrimitive p = e.getAsJsonPrimitive();
        return p.isString() ? p.getAsString() : null;
    }
}
