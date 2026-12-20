package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.function.UnaryOperator;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * Puts the templates of a tooth.json back into the package file migrated from it (lip pkg migrate,
 * protocol/lip-compatibility.7.scd, "lip pkg migrate"). The migration converts the values of the tooth.json as rendered;
 * this finds, in each string of the result, the rendered values of the templates of the tooth.json, also after the
 * conversions of paths, and writes the templates there instead (protocol/lip.toml.5.scd, "Templates"), with the variable
 * of the package id (tooth, or path for formats 1 and 2) renamed to id.
 * <p>
 * A string is written as a template only when it renders, with the top-level members of the result as written as its
 * variables, to the string the migration converted; any other string is written as text, in an escape block when it
 * holds "{{" or "{%". So the package file read from the result is the one migrated.
 */
final class ToothTemplates {
    private ToothTemplates() {
    }

    private static final Pattern DOLLAR_VARIABLE = Pattern.compile("\\$\\(([^)]+?)\\)");
    private static final Pattern CODE_BLOCK = Pattern.compile("\\{\\{.*?\\}\\}", Pattern.DOTALL);

    /** A template of the tooth.json: its rendered value, and its text as a template of lip.toml. */
    private static final class Source {
        final String value, template;

        Source(String value, String template) {
            this.value = value;
            this.template = template;
        }
    }

    /** A string of the result: where it is, and the value the migration converted. */
    private static final class Slot {
        final JsonElement parent;
        final String key;
        final int index;
        final String value;

        Slot(JsonElement parent, String key, int index, String value) {
            this.parent = parent;
            this.key = key;
            this.index = index;
            this.value = value;
        }

        void write(String text) {
            if (key != null) parent.getAsJsonObject().addProperty(key, text);
            else parent.getAsJsonArray().set(index, new JsonPrimitive(text));
        }
    }

    /** The conversions of protocol/lip-compatibility.7.scd, "tooth.json" to paths and globs, and the trailing '*' of a
     * directory placement that formats 1 and 2 drop. */
    private static final List<UnaryOperator<String>> CONVERSIONS = new ArrayList<>();

    static {
        CONVERSIONS.add(s -> s);
        CONVERSIONS.add(s -> s.replace('\\', '/'));
        CONVERSIONS.add(ToothCompat::normalize);
        CONVERSIONS.add(ToothTemplates::trimStars);
        CONVERSIONS.add(s -> ToothCompat.normalize(trimStars(s)));
    }

    /** A copy of the migrated package file with its strings written as templates where they can be. */
    static JsonObject restore(JsonObject migrated, JsonObject tooth) {
        List<Source> sources = sources(tooth);
        JsonObject result = migrated.deepCopy();
        List<Slot> slots = new ArrayList<>();
        collect(result, slots);

        List<String> written = new ArrayList<>();
        for (Slot s : slots) {
            String candidate = candidate(s.value, sources);
            written.add(candidate != null ? candidate : text(s.value));
        }
        for (int i = 0; i < slots.size(); i++) slots.get(i).write(written.get(i));

        // A template may use a top-level member that is itself written as a template, so they are checked until
        // none changes. Each change writes a template as text, so this ends.
        boolean changed = true;
        while (changed) {
            changed = false;
            for (int i = 0; i < slots.size(); i++) {
                String text = text(slots.get(i).value);
                if (!written.get(i).equals(text) && !slots.get(i).value.equals(render(written.get(i), result))) {
                    written.set(i, text);
                    slots.get(i).write(text);
                    changed = true;
                }
            }
        }

        // The whole file read back is the one migrated; were it not, the strings are written as text.
        JsonObject read;
        try {
            read = PackageTemplates.renderDocument(result);
        } catch (IllegalArgumentException e) {
            read = null;
        }
        if (!migrated.equals(read)) {
            for (Slot s : slots) s.write(text(s.value));
        }
        return result;
    }

    /**
     * The templates of the tooth.json, each with its value rendered: for format 3, with the members of the root as
     * variables; for formats 1 and 2, with $(variable) read as {{variable}}, and the variables version and path.
     * Longer values first, so that a value inside another one does not split it.
     */
    private static List<Source> sources(JsonObject tooth) {
        boolean v3 = ToothCompat.formatVersion(tooth) == 3;
        JsonObject model = tooth;
        if (!v3) {
            model = new JsonObject();
            model.addProperty("version", string(tooth, "version"));
            model.addProperty("path", string(tooth, "tooth"));
        }
        LinkedHashSet<String> texts = new LinkedHashSet<>();
        collectStrings(tooth, texts);
        List<Source> sources = new ArrayList<>();
        for (String text : texts) {
            String template = v3 ? text : DOLLAR_VARIABLE.matcher(text).replaceAll("{{$1}}");
            if (!template.contains("{{")) continue;
            String value;
            try {
                value = PackageTemplates.render(template, model);
            } catch (IllegalArgumentException e) {
                continue;
            }
            if (!value.isEmpty() && !value.equals(template)) {
                sources.add(new Source(value, renameVariable(template, v3 ? "tooth" : "path")));
            }
        }
        sources.sort((a, b) -> Integer.compare(b.value.length(), a.value.length()));
        return sources;
    }

    /** The string with the rendered values it contains replaced by their templates; null when it contains none. */
    private static String candidate(String value, List<Source> sources) {
        String candidate = value;
        for (Source source : sources) {
            for (UnaryOperator<String> convert : CONVERSIONS) {
                String from = convert.apply(source.value);
                if (!from.isEmpty() && candidate.contains(from)) {
                    candidate = candidate.replace(from, convert.apply(source.template));
                    break;
                }
            }
        }
        return candidate.equals(value) ? null : candidate;
    }

    /** The template with the variable name, where not a member of another value, renamed to id. */
    private static String renameVariable(String template, String name) {
        Pattern variable = Pattern.compile("(?<![\\w.])" + Pattern.quote(name) + "\\b");
        Matcher m = CODE_BLOCK.matcher(template);
        StringBuffer out = new StringBuffer();
        while (m.find()) {
            m.appendReplacement(out, Matcher.quoteReplacement(variable.matcher(m.group()).replaceAll("id")));
        }
        m.appendTail(out);
        return out.toString();
    }

    /**
     * The string as a template that renders to itself: itself, or, when it holds "{{" or "{%", in an escape block
     * {%{ }%} with as many '%' as it takes for the block not to end inside it.
     */
    static String text(String value) {
        if (!value.contains("{{") && !value.contains("{%")) return value;
        String percent = "%";
        while (value.contains("}" + percent + "}") || value.endsWith("}" + percent)) percent += "%";
        return "{" + percent + "{" + value + "}" + percent + "}";
    }

    /** A template rendered as lip renders it; null when it cannot be. */
    private static String render(String text, JsonObject root) {
        try {
            return PackageTemplates.render(text, root);
        } catch (IllegalArgumentException e) {
            return null;
        }
    }

    private static void collect(JsonElement node, List<Slot> slots) {
        if (node.isJsonObject()) {
            for (Map.Entry<String, JsonElement> m : new ArrayList<>(node.getAsJsonObject().entrySet())) {
                if (isString(m.getValue())) slots.add(new Slot(node, m.getKey(), -1, m.getValue().getAsString()));
                else collect(m.getValue(), slots);
            }
        } else if (node.isJsonArray()) {
            JsonArray array = node.getAsJsonArray();
            for (int i = 0; i < array.size(); i++) {
                if (isString(array.get(i))) slots.add(new Slot(node, null, i, array.get(i).getAsString()));
                else collect(array.get(i), slots);
            }
        }
    }

    private static void collectStrings(JsonElement node, LinkedHashSet<String> strings) {
        if (node.isJsonObject()) {
            for (Map.Entry<String, JsonElement> m : node.getAsJsonObject().entrySet()) collectStrings(m.getValue(), strings);
        } else if (node.isJsonArray()) {
            for (JsonElement e : node.getAsJsonArray()) collectStrings(e, strings);
        } else if (isString(node)) {
            strings.add(node.getAsString());
        }
    }

    private static boolean isString(JsonElement e) {
        return e.isJsonPrimitive() && e.getAsJsonPrimitive().isString();
    }

    private static String string(JsonObject o, String key) {
        JsonElement e = o.get(key);
        return e != null && isString(e) ? e.getAsString() : "";
    }

    private static String trimStars(String s) {
        int end = s.length();
        while (end > 0 && s.charAt(end - 1) == '*') end--;
        return s.substring(0, end);
    }
}
