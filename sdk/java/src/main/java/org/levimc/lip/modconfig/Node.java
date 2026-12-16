package org.levimc.lip.modconfig;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.Objects;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

/**
 * A JSON value as an editor edits it (lip-sdk(3), "modconfig": {@code Node { type, text, bool, keys, children }}). It
 * keeps the order of the members and the text of numbers.
 *
 * <pre>
 * object   keys().get(i) names children().get(i)
 * array    children()
 * string   text()
 * number   text(), the JSON text of the number
 * boolean  bool()
 * null     nothing
 * </pre>
 */
public final class Node {
    public static final String OBJECT = "object";
    public static final String ARRAY = "array";
    public static final String STRING = "string";
    public static final String NUMBER = "number";
    public static final String BOOLEAN = "boolean";
    public static final String NULL = "null";

    private final String type;
    private final String text;
    private final boolean bool;
    private final List<String> keys;
    private final List<Node> children;

    /** A node; null lists are empty, a null text is "". */
    public Node(String type, String text, boolean bool, List<String> keys, List<Node> children) {
        this.type = type;
        this.text = text == null ? "" : text;
        this.bool = bool;
        this.keys = keys == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(keys));
        this.children = children == null ? Collections.<Node>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(children));
    }

    /** One of {@link #OBJECT}, {@link #ARRAY}, {@link #STRING}, {@link #NUMBER}, {@link #BOOLEAN} and {@link #NULL}. */
    public String type() {
        return type;
    }

    /** The string, or the JSON text of the number; "" otherwise. */
    public String text() {
        return text;
    }

    /** The boolean; false otherwise. */
    public boolean bool() {
        return bool;
    }

    /** The names of the members of an object, in order; empty otherwise. */
    public List<String> keys() {
        return keys;
    }

    /** The members of an object or the elements of an array, in order; empty otherwise. */
    public List<Node> children() {
        return children;
    }

    @Override
    public boolean equals(Object o) {
        if (this == o) return true;
        if (!(o instanceof Node)) return false;
        Node n = (Node) o;
        return bool == n.bool && Objects.equals(type, n.type) && text.equals(n.text) && keys.equals(n.keys)
                && children.equals(n.children);
    }

    @Override
    public int hashCode() {
        return Objects.hash(type, text, bool, keys, children);
    }

    /** The JSON text of the value, or the reason for a malformed node. */
    @Override
    public String toString() {
        try {
            return ConfigParser.writeJson(toJson());
        } catch (ConfigException e) {
            return e.getMessage();
        }
    }

    /** The node of a Gson value; null for null. */
    static Node of(JsonElement v) {
        if (v == null) return null;
        if (v.isJsonNull()) return new Node(NULL, null, false, null, null);
        if (v.isJsonObject()) {
            List<String> keys = new ArrayList<>();
            List<Node> children = new ArrayList<>();
            for (Map.Entry<String, JsonElement> e : v.getAsJsonObject().entrySet()) {
                keys.add(e.getKey());
                children.add(of(e.getValue()));
            }
            return new Node(OBJECT, null, false, keys, children);
        }
        if (v.isJsonArray()) {
            List<Node> children = new ArrayList<>();
            for (JsonElement e : v.getAsJsonArray()) children.add(of(e));
            return new Node(ARRAY, null, false, null, children);
        }
        JsonPrimitive p = v.getAsJsonPrimitive();
        if (p.isBoolean()) return new Node(BOOLEAN, null, p.getAsBoolean(), null, null);
        if (p.isNumber()) return new Node(NUMBER, JsonValues.numberText(p), false, null, null);
        return new Node(STRING, p.getAsString(), false, null, null);
    }

    /** The Gson value of this node; fails with {@link ConfigException#VALUE} for a malformed node. */
    JsonElement toJson() throws ConfigException {
        if (type == null) throw new ConfigException(ConfigException.VALUE, "a node has no type");
        switch (type) {
            case NULL:
                return JsonNull.INSTANCE;
            case BOOLEAN:
                return new JsonPrimitive(bool);
            case STRING:
                return new JsonPrimitive(text);
            case NUMBER:
                if (!JsonValues.validNumber(text)) {
                    throw new ConfigException(ConfigException.VALUE, "\"" + text + "\" is not a number");
                }
                return JsonValues.number(text);
            case ARRAY: {
                JsonArray a = new JsonArray();
                for (Node c : children) a.add(value(c));
                return a;
            }
            case OBJECT: {
                if (keys.size() != children.size()) {
                    throw new ConfigException(ConfigException.VALUE, "the keys and the members of an object differ");
                }
                JsonObject o = new JsonObject();
                for (int i = 0; i < keys.size(); i++) {
                    if (o.has(keys.get(i))) {
                        throw new ConfigException(ConfigException.VALUE, "duplicate key \"" + keys.get(i) + "\"");
                    }
                    o.add(keys.get(i), value(children.get(i)));
                }
                return o;
            }
            default:
                throw new ConfigException(ConfigException.VALUE, "unknown node type \"" + type + "\"");
        }
    }

    /** The Gson value of {@code n}; fails with {@link ConfigException#VALUE} for a missing or malformed node. */
    static JsonElement value(Node n) throws ConfigException {
        if (n == null) throw new ConfigException(ConfigException.VALUE, "missing value");
        return n.toJson();
    }
}
