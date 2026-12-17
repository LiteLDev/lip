package org.levimc.lip.modorder;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.Engine;
import org.levimc.lip.engine.InstalledPackage;
import org.levimc.lip.engine.PackageException;
import org.levimc.lip.engine.TextFormats;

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

/**
 * The load order of the mods of an instance, kept in {@code mods/.load_order.json} (lip-modorder(5)).
 * <p>
 * A launcher writes the file before it starts the game ({@link #write}): a mod directory comes after the mod
 * directories of the packages that its package depends on, directly or through other installed packages (as the
 * state file records them); mod directories of packages that depend on each other form one group; mod directories
 * that do not depend on each other keep the preferred order, the names the launcher keeps for the instance followed
 * by the other directories by name. A reader loads the mod directories in the order of the file ({@link #load}).
 * <p>
 * Earlier versions of LeviLauncher for Android kept a preferred order in other files of {@code mods}, which
 * {@link #legacyPreferred} reads.
 */
public final class ModOrder {
    /** The load order file, relative to the directory {@code mods}. */
    public static final String FILE_NAME = ".load_order.json";
    /** The {@code format_version} written to the load order file. */
    public static final int FORMAT_VERSION = 1;

    /** The files in which earlier versions of LeviLauncher for Android kept the preferred order, in {@code mods}. */
    public static final String LEGACY_ORDER_FILE_NAME = "mods_load_order.json";
    public static final String LEGACY_CONFIG_FILE_NAME = "mods_config.json";
    public static final String LEGACY_MIGRATED_CONFIG_FILE_NAME = "mods_config.json.migrated";

    private static final String STATE_FILE = ".lip/state.json";
    private static final String MODS_PREFIX = "mods/";
    private static final String BARE_PREFIX = "github.com/LiteLDev/";

    private ModOrder() {
    }

    /**
     * The mod directories of an instance: the directories directly in {@code modsDir} whose names do not start with
     * {@code .}, in no particular order; null when {@code modsDir} does not exist.
     */
    public static List<String> folders(File modsDir) throws IOException {
        if (!modsDir.exists()) return null;
        File[] children = modsDir.listFiles();
        if (children == null) throw new IOException("cannot list " + modsDir);
        List<String> out = new ArrayList<>();
        for (File c : children) {
            if (c.isDirectory() && !c.getName().startsWith(".")) out.add(c.getName());
        }
        return out;
    }

    /**
     * The load order of the mod directories of {@code instanceDir} (lip-modorder(5), "Writing"), computed from them
     * and its state file; {@code preferred} is the preferred order of names that the launcher keeps for the instance,
     * null for none. Null when the instance has no directory {@code mods}. Fails with {@code ERR_PKG_TASK_CANCELLED}
     * when {@code cancel} fired, and with {@code ERR_PKG_OPERATION_FAILED} when the directory cannot be read.
     */
    public static List<String> compute(File instanceDir, List<String> preferred, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            return compute(instanceDir, preferred);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
        }
    }

    private static List<String> compute(File instanceDir, List<String> preferred) throws IOException {
        List<String> folders = folders(new File(instanceDir, "mods"));
        if (folders == null) return null;
        return order(folders, readState(instanceDir), preferred);
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled");
        }
    }

    /** The state file of the instance; null when it does not exist or cannot be read. */
    private static Engine.State readState(File instanceDir) {
        try {
            return Engine.State.parse(Files.readAllBytes(new File(instanceDir, STATE_FILE).toPath()));
        } catch (IOException | PackageException | RuntimeException e) {
            return null;
        }
    }

    /**
     * The load order of the mod directories {@code folders} given the state file {@code state} of the instance (null
     * for none) and its preferred order {@code preferred} (null for none), as lip-modorder(5), "Writing", computes it.
     */
    public static List<String> order(List<String> folders, Engine.State state, List<String> preferred) {
        List<InstalledPackage> packages = state == null
                ? Collections.<InstalledPackage>emptyList() : state.packages();

        // The owner of a mod directory: the first package with a file mods/<g> or below it, <g> equal to its name
        // ASCII case-insensitively.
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

        // The packages each package depends on, directly or through other packages of the state file.
        Map<String, List<Integer>> byId = new HashMap<>();
        for (int i = 0; i < packages.size(); i++) {
            byId.computeIfAbsent(fold(packages.get(i).id()), k -> new ArrayList<>()).add(i);
        }
        int n = packages.size();
        List<List<Integer>> direct = new ArrayList<>();
        for (InstalledPackage p : packages) {
            List<Integer> deps = new ArrayList<>();
            for (String key : p.deps().keySet()) {
                if (key.startsWith("@")) continue; // a fake dependency (@modpack, @library, ...) names no package
                List<Integer> to = byId.get(dependencyId(key));
                if (to != null) deps.addAll(to);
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

        // after[i]: the mod directories that mod directory i comes after, directly or through other mod directories.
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
        // The group of each mod directory: the first mod directory, in the preferred order, of those that come after
        // each other with it.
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

        // While a mod directory is left, take the first group, by its first mod directory, none of whose mod
        // directories comes after one left outside it.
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
            if (taken < 0) throw new IllegalStateException("no group is ready"); // groups are acyclic
            for (int i = left.nextSetBit(0); i >= 0; i = left.nextSetBit(i + 1)) {
                if (group[i] == taken) {
                    out.add(nodes.get(i).folder);
                    left.clear(i);
                }
            }
        }
        return out;
    }

    /** A mod directory and the index of the package that owns it, -1 for none. */
    private static final class Node {
        final String folder;
        final int pkg;

        Node(String folder, int pkg) {
            this.folder = folder;
            this.pkg = pkg;
        }
    }

    /**
     * Sorts {@code nodes} in the preferred order: each at the place of the first name of {@code preferred} equal to
     * its name, then the others by their names with A-Z replaced by a-z, then by their names.
     */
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

    /**
     * The folded package id that a dependency key names: its location, without a variant, with
     * {@code github.com/LiteLDev/} before a location without {@code /}.
     */
    private static String dependencyId(String key) {
        int hash = key.indexOf('#');
        String location = hash < 0 ? key : key.substring(0, hash);
        if (location.indexOf('/') < 0) location = BARE_PREFIX + location;
        return fold(location);
    }

    /** {@code s} with A-Z replaced by a-z. */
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

    /** The content of a load order file that holds {@code order}: {@code format_version} 1, indented, with a final newline. */
    public static byte[] content(List<String> order) {
        JsonObject o = new JsonObject();
        o.addProperty("format_version", FORMAT_VERSION);
        JsonArray a = new JsonArray();
        for (String name : order) a.add(name);
        o.add("order", a);
        String text = new GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create().toJson(o) + "\n";
        return text.getBytes(StandardCharsets.UTF_8);
    }

    /**
     * Computes the load order with the preferred order {@code preferred} (null for none) and writes it atomically to
     * {@code mods/.load_order.json} of {@code instanceDir}, leaving the file alone when its content would not change.
     * Writes nothing when the instance has no directory {@code mods}. A launcher writes it before it starts the game,
     * and a failure to write it does not keep the game from starting. Fails as {@link #compute} does.
     */
    public static void write(File instanceDir, List<String> preferred, Cancel cancel) throws LipException {
        List<String> order = compute(instanceDir, preferred, cancel);
        if (order == null) return;
        File file = new File(new File(instanceDir, "mods"), FILE_NAME);
        byte[] data = content(order);
        try {
            if (Arrays.equals(Files.readAllBytes(file.toPath()), data)) return;
        } catch (NoSuchFileException e) {
            // written below
        } catch (IOException e) {
            // rewritten below
        }
        try {
            TextFormats.writeAtomically(file, data);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
        }
    }

    /**
     * The order in which a reader loads the mod directories {@code folders} given the content of the load order file,
     * null when there is none (lip-modorder(5), "Reading"): first the mod directories that its {@code order} names,
     * in its order, each name compared with the names ignoring case, each mod directory at most once; then the others,
     * in ordinal order of their names. A file that is not a JSON file, or that does not hold an object whose
     * {@code order} is an array, gives the ordinal order of the names.
     */
    public static List<String> loadOrder(List<String> folders, byte[] file) {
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

    /**
     * The order in which a reader loads the mod directories of {@code instanceDir}; null when it has no {@code mods}.
     * Fails as {@link #compute} does.
     */
    public static List<String> load(File instanceDir, Cancel cancel) throws LipException {
        checkCancel(cancel);
        File modsDir = new File(instanceDir, "mods");
        List<String> folders;
        try {
            folders = folders(modsDir);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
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

    /**
     * The preferred order that the earlier files of LeviLauncher for Android in {@code modsDir} give, by the first of
     * them that exists (lip-modorder(5), "Preferred order"); empty when none gives one.
     */
    public static List<String> legacyPreferred(File modsDir) {
        Map<String, byte[]> files = new LinkedHashMap<>();
        for (String name : new String[] {LEGACY_ORDER_FILE_NAME, LEGACY_MIGRATED_CONFIG_FILE_NAME, LEGACY_CONFIG_FILE_NAME}) {
            File f = new File(modsDir, name);
            try {
                files.put(name, Files.readAllBytes(f.toPath()));
            } catch (NoSuchFileException e) {
                // does not exist
            } catch (IOException e) {
                // It exists but cannot be read: mods_load_order.json then gives the empty order.
                if (name.equals(LEGACY_ORDER_FILE_NAME) && f.exists()) files.put(name, new byte[0]);
            }
        }
        return legacyPreferredFrom(files);
    }

    /** {@link #legacyPreferred} over the contents of the files that exist, by name. */
    public static List<String> legacyPreferredFrom(Map<String, byte[]> files) {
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

    /**
     * The names that a {@code mods_config.json} gives: those of its elements that are objects with a string
     * {@code name} and a number {@code order}, each with the integer part of the {@code order} of the last element
     * that gives it, ordered by it, those of equal order in the order of the first elements that give them.
     */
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
            // The integer part; + 0.0 turns -0.0 into 0.0, which compares equal to it.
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
