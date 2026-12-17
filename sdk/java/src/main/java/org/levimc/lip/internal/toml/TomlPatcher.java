package org.levimc.lip.internal.toml;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

/**
 * Changes the text of a TOML file so that it represents another JSON value, keeping what it can of the text as it
 * is: the comments, the order of the keys and the layout of what did not change. A key whose value changed gets the
 * new value in place of the old one; a key or a table that is gone is removed with its lines; a new key goes after
 * the last key of its table, and a new table after the tables it belongs with.
 *
 * <p>What this cannot do, such as a value that changed between a table and something else, makes {@link #patch}
 * return null: the caller writes the value whole instead ({@link TomlJson#serialize}). What {@link #patch} returns
 * always reads back ({@link TomlJson#parse}) as the new value.
 */
public final class TomlPatcher {
    private TomlPatcher() {
    }

    /** A step of a path to a value: the name of a member of an object, or the index of an element of an array. */
    private static final class Step {
        final String name;
        final int index;

        private Step(String name, int index) {
            this.name = name;
            this.index = index;
        }

        static Step member(String name) {
            return new Step(name, -1);
        }

        static Step element(int index) {
            return new Step(null, index);
        }

        @java.lang.Override
        public boolean equals(Object o) {
            return o instanceof Step && Objects.equals(name, ((Step) o).name) && index == ((Step) o).index;
        }

        @java.lang.Override
        public int hashCode() {
            return Objects.hash(name, index);
        }

        @java.lang.Override
        public String toString() {
            return name == null ? "[" + index + "]" : "." + name;
        }
    }

    /** A table of the text: the root, a [table], or an element of an [[array of tables]]. */
    private static final class Context {
        final List<Step> path;
        /** The header; null for the root. */
        final TomlReader.Statement node;
        final List<TomlReader.Statement> items;
        boolean removed;

        Context(List<Step> path, TomlReader.Statement node, List<TomlReader.Statement> items) {
            this.path = path;
            this.node = node;
            this.items = items;
        }

        /** Where what the table holds ends: after its last key, or after its header. */
        int end() {
            return items.isEmpty() ? node.end : items.get(items.size() - 1).end;
        }
    }

    /** A change of the text: what replaces the characters from start to end, end excluded. */
    private static final class Edit {
        final int start, end, order;
        final String text;

        Edit(int start, int end, String text, int order) {
            this.start = start;
            this.end = end;
            this.text = text;
            this.order = order;
        }
    }

    /** A key of the text, with the table it is in. */
    private static final class Key {
        final Context context;
        final TomlReader.Statement item;

        Key(Context context, TomlReader.Statement item) {
            this.context = context;
            this.item = item;
        }
    }

    /** Thrown inside when the text cannot be changed so; {@link #patch} then returns null. */
    private static final class CannotPatch extends RuntimeException {
        private static final long serialVersionUID = 1L;

        CannotPatch() {
            super(null, null, false, false);
        }
    }

    /**
     * The text of a TOML file whose value is {@code old}, changed to represent {@code updated}; null when that cannot be
     * done while keeping the rest of the text. {@code old} is the value of {@code text}, as {@link TomlJson#parse}
     * reads it.
     */
    public static String patch(String text, JsonObject old, JsonObject updated) {
        try {
            String patched = tryPatch(text, old, updated);
            return patched != null && TomlJson.parse(patched).equals(updated) ? patched : null;
        } catch (CannotPatch | IllegalArgumentException | IllegalStateException | IndexOutOfBoundsException e) {
            return null;
        }
    }

    private static String tryPatch(String text, JsonObject old, JsonObject updated) {
        List<Context> contexts = contexts(TomlReader.statements(text), old);

        // The paths of the values that a key holds whole, and those that a table or a key is below, which the text
        // defines.
        Map<String, Key> keys = new LinkedHashMap<>();
        Set<String> defined = new HashSet<>();
        for (Context context : contexts) {
            define(defined, context.path);
            for (TomlReader.Statement item : context.items) {
                List<Step> path = concat(context.path, item.key);
                keys.put(text(path), new Key(context, item));
                define(defined, path);
            }
        }

        List<Edit> edits = new ArrayList<>();
        int[] order = {0};

        // Tables that are gone.
        for (Context context : contexts) {
            if (context.node == null) continue;
            JsonElement now = get(updated, context.path);
            if (now == null) {
                context.removed = true;
                edits.add(new Edit(lineStart(text, context.node.start), context.end(), "", order[0]++));
            } else if (!now.isJsonObject()) {
                return null;
            }
        }

        // Keys that are gone or hold another value.
        for (Key key : keys.values()) {
            if (key.context.removed) continue;
            List<Step> steps = concat(key.context.path, key.item.key);
            JsonElement before = get(old, steps), now = get(updated, steps);
            if (now == null) {
                edits.add(new Edit(lineStart(text, key.item.start), key.item.end, "", order[0]++));
            } else if (!Objects.equals(before, now)) {
                edits.add(new Edit(key.item.valueStart, key.item.valueEnd, TomlJson.inline(now), order[0]++));
            }
        }

        // What is new.
        if (!add(text, contexts, keys, defined, updated, new ArrayList<>(), edits, order)) return null;

        StringBuilder result = new StringBuilder(text);
        // From the end of the text, so that each edit leaves the places of the others as they are; at one place, what
        // is removed first, then what is inserted, the last insertion first.
        List<Edit> sorted = new ArrayList<>(edits);
        sorted.sort((a, b) -> {
            if (a.start != b.start) return Integer.compare(b.start, a.start);
            boolean ar = a.end > a.start, br = b.end > b.start;
            if (ar != br) return ar ? -1 : 1;
            return Integer.compare(b.order, a.order);
        });
        for (Edit edit : sorted) result.replace(edit.start, edit.end, edit.text);
        return result.toString();
    }

    /** The tables of the text, the root first, each with the path of its value in {@code old}. */
    private static List<Context> contexts(List<TomlReader.Statement> statements, JsonObject old) {
        List<Context> contexts = new ArrayList<>();
        Context current = new Context(new ArrayList<>(), null, new ArrayList<>());
        contexts.add(current);
        // How many elements of each array of tables the text has defined so far.
        Map<String, Integer> counts = new HashMap<>();
        for (TomlReader.Statement s : statements) {
            if (!s.header) {
                current.items.add(s);
                continue;
            }
            List<Step> path = new ArrayList<>();
            for (int i = 0; i < s.key.size(); i++) {
                path.add(Step.member(s.key.get(i)));
                boolean last = i == s.key.size() - 1;
                if (last && s.arrayHeader) {
                    String key = text(path);
                    int index = counts.getOrDefault(key, 0);
                    counts.put(key, index + 1);
                    path.add(Step.element(index));
                } else if (!last) {
                    JsonElement v = get(old, path);
                    // A table below an array of tables belongs to its last element so far.
                    if (v != null && v.isJsonArray()) path.add(Step.element(counts.getOrDefault(text(path), 0) - 1));
                }
            }
            current = new Context(path, s, new ArrayList<>());
            contexts.add(current);
        }
        return contexts;
    }

    /** Adds what the new value has at {@code path} and the text does not define. */
    private static boolean add(String text, List<Context> contexts, Map<String, Key> keys, Set<String> defined,
            JsonObject updated, List<Step> path, List<Edit> edits, int[] order) {
        JsonElement at = get(updated, path);
        if (at == null || !at.isJsonObject()) return false;
        for (Map.Entry<String, JsonElement> m : at.getAsJsonObject().entrySet()) {
            String name = m.getKey();
            JsonElement member = m.getValue();
            if (member == null || member.isJsonNull()) return false;
            List<Step> memberPath = concat(path, Collections.singletonList(name));
            String memberText = text(memberPath);
            if (keys.containsKey(memberText)) continue;

            if (defined.contains(memberText)) {
                if (member.isJsonObject()) {
                    if (!add(text, contexts, keys, defined, updated, memberPath, edits, order)) return false;
                } else if (member.isJsonArray()) {
                    // Where the new elements of an array of tables go: after the last one of the text, each after
                    // the one before it.
                    Integer place = null;
                    JsonArray array = member.getAsJsonArray();
                    for (int i = 0; i < array.size(); i++) {
                        List<Step> elementPath = new ArrayList<>(memberPath);
                        elementPath.add(Step.element(i));
                        Context existing = find(contexts, elementPath);
                        if (existing != null) {
                            if (!add(text, contexts, keys, defined, updated, elementPath, edits, order)) return false;
                            place = regionEnd(text, contexts, existing);
                        } else if (array.get(i).isJsonObject() && place != null) {
                            JsonArray one = new JsonArray();
                            one.add(array.get(i).deepCopy());
                            edits.add(block(text, place, headers(memberPath), one, order[0]++));
                        } else {
                            return false;
                        }
                    }
                } else {
                    return false;
                }
                continue;
            }

            // A member that the text does not define: in the table of its object, as a key or under a header of its
            // own.
            Context owner = find(contexts, path);
            boolean headed = TomlJson.isHeaded(member);
            if (owner != null && !headed) {
                int end = keyEnd(text, owner, contexts);
                edits.add(new Edit(end, end, line(text, end, TomlJson.quoteKey(name) + " = " + TomlJson.inline(member)
                        + "\n"), order[0]++));
            } else if (owner != null || !hasElement(path)) {
                int place = owner == null ? text.length() : regionEnd(text, contexts, owner);
                if (headed) {
                    edits.add(block(text, place, headers(memberPath), member.deepCopy(), order[0]++));
                } else {
                    JsonObject one = new JsonObject();
                    one.add(name, member.deepCopy());
                    edits.add(block(text, place, headers(path), one, order[0]++));
                }
            } else {
                return false;
            }
        }
        return true;
    }

    private static boolean hasElement(List<Step> path) {
        for (Step s : path) if (s.name == null) return true;
        return false;
    }

    /** A value written under its own header at a place of the text, after an empty line. */
    private static Edit block(String text, int at, List<String> path, JsonElement value, int order) {
        String block = TomlJson.serializeAt(path, value);
        String before = at == 0 ? "" : text.charAt(at - 1) != '\n' ? "\n\n" : "\n";
        return new Edit(at, at, before + block, order);
    }

    /** A line inserted at a place, after a line break when the text before it does not end with one. */
    private static String line(String text, int at, String line) {
        return at > 0 && text.charAt(at - 1) != '\n' ? "\n" + line : line;
    }

    /**
     * Where a new key of a table goes: after its last key, or after its header; for the root, before the first table
     * and the comments above it.
     */
    private static int keyEnd(String text, Context context, List<Context> contexts) {
        if (!context.items.isEmpty()) return context.items.get(context.items.size() - 1).end;
        if (context.node != null) return context.node.end;
        if (contexts.size() < 2) return text.length();
        TomlReader.Statement first = contexts.get(1).node;
        return lineStart(text, Math.min(first.start, first.triviaStart));
    }

    /** The end of what a table holds in the text: of the last table after it that is below it. */
    private static int regionEnd(String text, List<Context> contexts, Context context) {
        if (context.node == null) return text.length();
        int index = contexts.indexOf(context);
        Context last = context;
        for (int i = index + 1; i < contexts.size(); i++) {
            if (!startsWith(contexts.get(i).path, context.path)) break;
            last = contexts.get(i);
        }
        return last.end();
    }

    private static boolean startsWith(List<Step> path, List<Step> prefix) {
        return path.size() >= prefix.size() && path.subList(0, prefix.size()).equals(prefix);
    }

    private static Context find(List<Context> contexts, List<Step> path) {
        for (Context c : contexts) if (!c.removed && c.path.equals(path)) return c;
        return null;
    }

    /** The names of a header: the members of the path, without the elements of arrays. */
    private static List<String> headers(List<Step> path) {
        List<String> names = new ArrayList<>();
        for (Step s : path) if (s.name != null) names.add(s.name);
        return names;
    }

    /** Marks the path and every path above it as defined by the text. */
    private static void define(Set<String> defined, List<Step> path) {
        for (int i = 1; i <= path.size(); i++) defined.add(text(path.subList(0, i)));
    }

    private static String text(List<Step> path) {
        StringBuilder b = new StringBuilder();
        for (Step s : path) b.append(s);
        return b.toString();
    }

    private static List<Step> concat(List<Step> path, List<String> names) {
        List<Step> out = new ArrayList<>(path);
        for (String n : names) out.add(Step.member(n));
        return out;
    }

    /** The start of the line of a position when only spaces are before it on its line, else the position. */
    private static int lineStart(String text, int offset) {
        int start = offset;
        while (start > 0 && (text.charAt(start - 1) == ' ' || text.charAt(start - 1) == '\t')) start--;
        return start == 0 || text.charAt(start - 1) == '\n' ? start : offset;
    }

    /** The value at a path, or null. */
    private static JsonElement get(JsonElement root, List<Step> path) {
        JsonElement node = root;
        for (Step step : path) {
            if (step.name != null && node.isJsonObject()) {
                node = node.getAsJsonObject().get(step.name);
            } else if (step.name == null && node.isJsonArray() && step.index >= 0
                    && step.index < node.getAsJsonArray().size()) {
                node = node.getAsJsonArray().get(step.index);
            } else {
                return null;
            }
            if (node == null || node instanceof JsonNull) return null;
        }
        return node;
    }
}
