package org.levimc.lip.modconfig;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** Interactive editor over a mod configuration value (prot/lip-sdk.3.scd, "modconfig"). Invalid edits throw {@link LipException} ({@code ERR_MODCFG_VALUE}). */
public final class ConfigEditor {
    static final class Outcome {
        private final boolean taken;
        private final String reason;
        private final Problem problem;
        private final String name;

        boolean taken() {
            return taken;
        }

        String reason() {
            return reason;
        }

        Problem problem() {
            return problem;
        }

        String name() {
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

    enum Problem { READ_ONLY, TOML_NULL, EXISTS, EMPTY_NAME, SCHEMA, FAILED }

    private final ModConfigService service;
    private final String rel;
    private final String format;
    private final boolean schemaMember;
    private JsonElement root;
    private Report report;
    private boolean dirty;

    ConfigEditor(ModConfigService service, String rel, ReadResult read) {
        this.service = service;
        this.rel = rel;
        this.format = read.format;
        this.root = read.value;
        this.report = read.report;
        this.schemaMember = read.schemaMember;
    }

    public Node value() {
        return Node.of(root);
    }

    Node root() {
        return value();
    }

    public Report report() {
        return report;
    }

    boolean isDirty() {
        return dirty;
    }

    boolean isToml() {
        return ConfigFiles.FORMAT_TOML.equals(format);
    }

    static String pointer(List<String> path) {
        String p = "";
        for (String t : path) p = JsonValues.child(p, t);
        return p;
    }

    static List<String> parsePointer(String location) throws LipException {
        if (location == null || location.isEmpty()) return Collections.emptyList();
        if (!location.startsWith("/")) {
            throw new LipException(ErrorCodes.ERR_MODCFG_VALUE, "invalid JSON Pointer: " + location);
        }
        String[] parts = location.substring(1).split("/", -1);
        List<String> out = new ArrayList<>(parts.length);
        for (String part : parts) {
            out.add(part.replace("~1", "/").replace("~0", "~"));
        }
        return out;
    }

    Node get(List<String> path) {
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

    public boolean isReadOnly(String location) {
        try {
            return isReadOnly(parsePointer(location));
        } catch (LipException e) {
            return false;
        }
    }

    boolean isReadOnly(List<String> path) {
        return schemaMember && path.size() == 1 && "$schema".equals(path.get(0));
    }

    public void set(String location, Node value) throws LipException {
        requireOk(set(parsePointer(location), value));
    }

    Outcome set(List<String> path, Node node) {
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

    public void addMember(String location, String key) throws LipException {
        if (key == null) throw new LipException(ErrorCodes.ERR_MODCFG_VALUE, "member key must not be null");
        requireOk(addMember(parsePointer(location), key, new Node(Node.STRING, "", false, null, null)));
    }

    Outcome addMember(List<String> objectPath, String name, Node node) {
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

    public void addElement(String location) throws LipException {
        requireOk(addElement(parsePointer(location), new Node(Node.STRING, "", false, null, null)));
    }

    Outcome addElement(List<String> arrayPath, Node node) {
        JsonElement value = json(node);
        if (value == null) return Outcome.problem(Problem.FAILED);
        JsonElement after = root.deepCopy();
        JsonElement target = at(after, arrayPath);
        if (target == null || !target.isJsonArray()) return Outcome.problem(Problem.FAILED);
        target.getAsJsonArray().add(value.deepCopy());
        return apply(after, pointer(arrayPath));
    }

    public void remove(String location) throws LipException {
        requireOk(remove(parsePointer(location)));
    }

    Outcome remove(List<String> path) {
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

    private static void requireOk(Outcome o) throws LipException {
        if (o.taken()) return;
        String msg = o.reason() != null ? o.reason() : String.valueOf(o.problem());
        throw new LipException(ErrorCodes.ERR_MODCFG_VALUE, msg);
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

    void save() throws ConfigException {
        service.save(rel, root);
        dirty = false;
    }

    static Node newValue(String type, String text) {
        switch (type) {
            case Node.OBJECT: return new Node(Node.OBJECT, null, false, null, null);
            case Node.ARRAY: return new Node(Node.ARRAY, null, false, null, null);
            case Node.BOOLEAN: return new Node(Node.BOOLEAN, null, "true".equals(text), null, null);
            case Node.NUMBER: return JsonValues.validNumber(text) ? new Node(Node.NUMBER, text, false, null, null) : null;
            case Node.NULL: return new Node(Node.NULL, null, false, null, null);
            default: return new Node(Node.STRING, text, false, null, null);
        }
    }

    static String typeOf(Node v) {
        return v == null ? Node.NULL : v.type();
    }
}
