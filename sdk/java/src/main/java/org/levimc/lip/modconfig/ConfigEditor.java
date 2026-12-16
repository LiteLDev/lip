package org.levimc.lip.modconfig;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;

import java.util.ArrayList;
import java.util.List;

/**
 * The state of one configuration file being edited as a tree: the value, the report of its validation, and the
 * edits (change a value, add or remove a member or an element). An edit is taken only when it adds no validation
 * error at the place it changes or below it (errors the file already had do not stop an edit), and TOML takes no
 * null. A place is the list of member names and indexes from the root to the value.
 */
public final class ConfigEditor {
    /** What became of an edit. */
    public static final class Outcome {
        private final boolean taken;

        public boolean taken() {
            return taken;
        }

        private final String reason;

        /** Why not, in English, from the schema; null when taken, or when {@link #problem()} says why. */
        public String reason() {
            return reason;
        }

        private final Problem problem;

        public Problem problem() {
            return problem;
        }

        private final String name;

        /** The name of a member that exists, for {@link Problem#EXISTS}. */
        public String name() {
            return name;
        }

        Outcome(boolean taken, String reason, Problem problem, String name) {
            this.taken = taken;
            this.reason = reason;
            this.problem = problem;
            this.name = name;
        }

        static Outcome ok() {
            return new Outcome(true, null, null, null);
        }

        static Outcome problem(Problem p) {
            return new Outcome(false, null, p, null);
        }
    }

    public enum Problem { READ_ONLY, TOML_NULL, EXISTS, EMPTY_NAME, SCHEMA, FAILED }

    private final ModConfigService service;
    private final String rel;
    private final String format;
    private final boolean schemaMember;
    private JsonElement root;
    private Report report;
    private boolean dirty;

    /** For a file that was read and parsed. */
    public ConfigEditor(ModConfigService service, String rel, ReadResult read) {
        this.service = service;
        this.rel = rel;
        this.format = read.format;
        this.root = read.value;
        this.report = read.report;
        this.schemaMember = read.schemaMember;
    }

    /** The value being edited. */
    public Node root() {
        return Node.of(root);
    }

    public Report report() {
        return report;
    }

    public boolean isDirty() {
        return dirty;
    }

    public boolean isToml() {
        return ConfigFiles.FORMAT_TOML.equals(format);
    }

    /** The JSON Pointer of a place. */
    public static String pointer(List<String> path) {
        String p = "";
        for (String t : path) p = JsonValues.child(p, t);
        return p;
    }

    /** The value at a place, or null. */
    public Node get(List<String> path) {
        return Node.of(at(root, path));
    }

    private static JsonElement child(JsonElement parent, String token) {
        if (parent == null) return null;
        if (parent.isJsonObject()) return parent.getAsJsonObject().get(token);
        if (parent.isJsonArray()) {
            try {
                int i = Integer.parseInt(token);
                JsonArray a = parent.getAsJsonArray();
                return i >= 0 && i < a.size() ? a.get(i) : null;
            } catch (NumberFormatException e) {
                return null;
            }

        }
        return null;
    }

    /** Whether the value at a place is not to be edited: the member {@code $schema} of the file, which says where its schema is. */
    public boolean isReadOnly(List<String> path) {
        return schemaMember && path.size() == 1 && "$schema".equals(path.get(0));
    }

    /** Changes the value at a place; the root is the empty place. A malformed node is {@link Problem#FAILED}. */
    public Outcome set(List<String> path, Node node) {
        if (isReadOnly(path)) return Outcome.problem(Problem.READ_ONLY);
        JsonElement value = json(node);
        if (value == null) return Outcome.problem(Problem.FAILED);
        JsonElement after = root.deepCopy();
        if (path.isEmpty()) {
            after = value.deepCopy();
        } else if (!replace(after, path, value.deepCopy())) {
            return Outcome.problem(Problem.FAILED);
        }
        return apply(after, pointer(path));
    }

    /** Adds a member to the object at a place. */
    public Outcome addMember(List<String> objectPath, String name, Node node) {
        JsonElement value = json(node);
        if (value == null) return Outcome.problem(Problem.FAILED);
        JsonElement after = root.deepCopy();
        JsonElement target = at(after, objectPath);
        if (target == null || !target.isJsonObject()) return Outcome.problem(Problem.FAILED);
        if (name.isEmpty()) return Outcome.problem(Problem.EMPTY_NAME);
        if (target.getAsJsonObject().has(name)) return new Outcome(false, null, Problem.EXISTS, name);
        if (isReadOnly(append(objectPath, name))) return Outcome.problem(Problem.READ_ONLY);
        target.getAsJsonObject().add(name, value.deepCopy());
        return apply(after, pointer(objectPath));
    }

    /** Adds an element at the end of the array at a place. */
    public Outcome addElement(List<String> arrayPath, Node node) {
        JsonElement value = json(node);
        if (value == null) return Outcome.problem(Problem.FAILED);
        JsonElement after = root.deepCopy();
        JsonElement target = at(after, arrayPath);
        if (target == null || !target.isJsonArray()) return Outcome.problem(Problem.FAILED);
        target.getAsJsonArray().add(value.deepCopy());
        return apply(after, pointer(arrayPath));
    }

    /** Removes the member or the element at a place. */
    public Outcome remove(List<String> path) {
        if (path.isEmpty() || isReadOnly(path)) return Outcome.problem(path.isEmpty() ? Problem.FAILED : Problem.READ_ONLY);
        JsonElement after = root.deepCopy();
        List<String> parentPath = path.subList(0, path.size() - 1);
        JsonElement parent = at(after, parentPath);
        String last = path.get(path.size() - 1);
        if (parent == null) return Outcome.problem(Problem.FAILED);
        if (parent.isJsonObject()) {
            if (parent.getAsJsonObject().remove(last) == null) return Outcome.problem(Problem.FAILED);
        } else if (parent.isJsonArray()) {
            try {
                int i = Integer.parseInt(last);
                if (i < 0 || i >= parent.getAsJsonArray().size()) return Outcome.problem(Problem.FAILED);
                parent.getAsJsonArray().remove(i);
            } catch (NumberFormatException e) {
                return Outcome.problem(Problem.FAILED);
            }
        } else {
            return Outcome.problem(Problem.FAILED);
        }
        return apply(after, pointer(parentPath));
    }

    private static JsonElement json(Node node) {
        try {
            return Node.value(node);
        } catch (ConfigException e) {
            return null;
        }
    }

    private static List<String> append(List<String> path, String token) {
        List<String> p = new ArrayList<>(path);
        p.add(token);
        return p;
    }

    private static JsonElement at(JsonElement from, List<String> path) {
        JsonElement cur = from;
        for (String t : path) cur = child(cur, t);
        return cur;
    }

    private static boolean replace(JsonElement from, List<String> path, JsonElement value) {
        JsonElement parent = at(from, path.subList(0, path.size() - 1));
        String last = path.get(path.size() - 1);
        if (parent == null) return false;
        if (parent.isJsonObject()) {
            if (!parent.getAsJsonObject().has(last)) return false;
            parent.getAsJsonObject().add(last, value);
            return true;
        }

        if (parent.isJsonArray()) {
            try {
                int i = Integer.parseInt(last);
                if (i < 0 || i >= parent.getAsJsonArray().size()) return false;
                parent.getAsJsonArray().set(i, value);
                return true;
            } catch (NumberFormatException e) {
                return false;
            }

        }
        return false;
    }

    private Outcome apply(JsonElement after, String location) {
        try {
            CheckResult check = service.check(rel, root, after, location);
            if (check.nullRejected) return Outcome.problem(Problem.TOML_NULL);
            if (check.reason != null) return new Outcome(false, check.reason, Problem.SCHEMA, null);
            root = after;
            report = check.report;
            dirty = true;
            return Outcome.ok();
        } catch (ConfigException e) {
            return Outcome.problem(Problem.FAILED);
        }
    }

    /** Writes the file. */
    public void save() throws ConfigException {
        service.save(rel, root);
        dirty = false;
    }

    /** A new value of the given kind, with a text for the scalars; null when the text is not a number. */
    public static Node newValue(String type, String text) {
        switch (type) {
            case Node.OBJECT: return new Node(Node.OBJECT, null, false, null, null);
            case Node.ARRAY: return new Node(Node.ARRAY, null, false, null, null);
            case Node.BOOLEAN: return new Node(Node.BOOLEAN, null, "true".equals(text), null, null);
            case Node.NUMBER: return JsonValues.validNumber(text) ? new Node(Node.NUMBER, text, false, null, null) : null;
            case Node.NULL: return new Node(Node.NULL, null, false, null, null);
            default: return new Node(Node.STRING, text, false, null, null);
        }
    }

    /** The kind of a value: object, array, string, number, boolean or null (also for a null node). */
    public static String typeOf(Node v) {
        return v == null ? Node.NULL : v.type();
    }
}
