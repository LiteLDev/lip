package org.levimc.lip.serverfiles;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * server.properties, the file of the properties of the server, edited by replacing the values of the properties that
 * the user changed and nothing else (lip-tui(1), "Configuration"). Pure text: reading and writing the file is the
 * caller's.
 */
public final class ServerProperties {
    public static final String FILE_NAME = "server.properties";

    private static final Pattern ALLOWED = Pattern.compile("^Allowed values:(.*)$", Pattern.CASE_INSENSITIVE);
    private static final Pattern QUOTED = Pattern.compile("\"([^\"]*)\"");
    // What is left of a list of quoted choices: "a", "b", or "c".
    private static final Pattern LIST_REST = Pattern.compile("^[\\s,.]*(or[\\s,.]*)?$");
    private static final Pattern BARE_BOOLEAN = Pattern.compile("^true,?\\s+(or\\s+)?false\\.?$");
    // "Integers in the range [1, 65535]", "0-65535".
    private static final Pattern RANGE = Pattern.compile(
            "^(?:Integers in the range\\s*)?\\[?\\s*(-?\\d+)\\s*(?:,|-)\\s*(-?\\d+)\\s*\\]?\\.?$", Pattern.CASE_INSENSITIVE);
    // "Any positive integer", "Any non-negative integer.", "Positive integer equal to 5 or greater."; not "A positive
    // integer ..., or "unlimited"", which has a quoted choice.
    private static final Pattern INTEGER = Pattern.compile("\\binteger\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern NON_NEGATIVE = Pattern.compile("\\bnon-negative\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern POSITIVE = Pattern.compile("(?<!non-)\\bpositive\\b", Pattern.CASE_INSENSITIVE);
    // "..., or 0 to disable limits", "If set to 0 or removed then ...".
    private static final Pattern OR_ZERO = Pattern.compile("\\b(?:or|set to)\\s+0\\b", Pattern.CASE_INSENSITIVE);
    // "at least 5", "equal to 5 or greater".
    private static final Pattern AT_LEAST = Pattern.compile(
            "\\bat least\\s+(-?\\d+)\\b|(-?\\d+)\\s+or\\s+(?:greater|more|higher|above)\\b", Pattern.CASE_INSENSITIVE);
    // "no greater than 2147483647", "at most 8".
    private static final Pattern AT_MOST = Pattern.compile(
            "\\b(?:no (?:greater|more|higher) than|at most)\\s+(-?\\d+)\\b", Pattern.CASE_INSENSITIVE);

    /** The lines with their line breaks: concatenated, they are the file. */
    private final List<String> lines;
    private final List<ServerProperty> properties;

    private ServerProperties(List<String> lines, List<ServerProperty> properties) {
        this.lines = lines;
        this.properties = properties;
    }

    /** The properties, in the order of the file. */
    public List<ServerProperty> properties() {
        return Collections.unmodifiableList(properties);
    }

    /** Whether a property was changed. */
    public boolean changed() {
        for (ServerProperty p : properties) if (p.changed()) return true;
        return false;
    }

    /** Reads the text of server.properties. */
    public static ServerProperties parse(String text) {
        List<String> lines = new ArrayList<>();
        for (int start = 0; start < text.length(); ) {
            int end = text.indexOf('\n', start);
            end = end < 0 ? text.length() : end + 1;
            lines.add(text.substring(start, end));
            start = end;
        }
        List<ServerProperty> properties = new ArrayList<>();
        for (int i = 0; i < lines.size(); i++) {
            String content = content(lines.get(i));
            int equals = content.indexOf('=');
            if (content.startsWith("#") || equals < 0) continue;
            List<String> comment = new ArrayList<>();
            for (int j = i + 1; j < lines.size(); j++) {
                String next = trimStart(content(lines.get(j)));
                if (!next.startsWith("#")) break;
                comment.add(trim(next.substring(1)));
            }
            String key = content.substring(0, equals);
            while (key.startsWith("﻿")) key = key.substring(1);
            properties.add(new ServerProperty(i, trim(key), content.substring(equals + 1),
                    Collections.unmodifiableList(comment), typeOf(comment)));
        }
        return new ServerProperties(lines, properties);
    }

    /** The value of the first property of {@code key}; null when there is none. */
    public String get(String key) {
        ServerProperty p = find(key);
        return p == null ? null : p.value();
    }

    /** The first property of {@code key}; null when there is none. */
    public ServerProperty find(String key) {
        for (ServerProperty p : properties) if (p.key().equals(key)) return p;
        return null;
    }

    /**
     * Sets the value of the first property of {@code key}; throws IllegalArgumentException when there is none, or the
     * value is not of its type.
     */
    public void set(String key, String value) {
        ServerProperty p = find(key);
        if (p == null) throw new IllegalArgumentException("There is no property " + key + ".");
        set(p, value);
    }

    /** Sets the value of a property of this file; throws IllegalArgumentException when it is not of its type. */
    public void set(ServerProperty property, String value) {
        String error = property.type().check(value);
        if (error != null) throw new IllegalArgumentException(error);
        property.value = value;
    }

    /** Gives a property back the value read, whatever its type. */
    public static void reset(ServerProperty property) {
        property.value = property.original();
    }

    /** The file with the values of the changed properties replaced, every other character kept. */
    public String serialize() {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < lines.size(); i++) {
            ServerProperty property = null;
            for (ServerProperty p : properties) {
                if (p.line == i && p.changed()) {
                    property = p;
                    break;
                }
            }
            String line = lines.get(i);
            if (property == null) {
                text.append(line);
                continue;
            }
            String content = content(line);
            text.append(content, 0, content.indexOf('=') + 1).append(property.value).append(line.substring(content.length()));
        }
        return text.toString();
    }

    /** A line without its line break. */
    private static String content(String line) {
        int end = line.length();
        while (end > 0 && line.charAt(end - 1) == '\n') end--;
        while (end > 0 && line.charAt(end - 1) == '\r') end--;
        return line.substring(0, end);
    }

    private static String trimStart(String s) {
        int i = 0;
        while (i < s.length() && Character.isWhitespace(s.charAt(i))) i++;
        return s.substring(i);
    }

    private static String trim(String s) {
        int end = s.length();
        while (end > 0 && Character.isWhitespace(s.charAt(end - 1))) end--;
        return trimStart(s.substring(0, end));
    }

    /** The type that the "Allowed values:" line of a comment gives. */
    static PropertyType typeOf(List<String> comment) {
        String allowed = null;
        for (String line : comment) {
            Matcher m = ALLOWED.matcher(line);
            if (m.find()) {
                allowed = trim(m.group(1));
                break;
            }
        }
        if (allowed == null) return PropertyType.TEXT;
        List<String> quoted = new ArrayList<>();
        Matcher q = QUOTED.matcher(allowed);
        while (q.find()) quoted.add(q.group(1));
        String rest = QUOTED.matcher(allowed).replaceAll("");
        List<String> bool = Arrays.asList("true", "false");
        if (quoted.isEmpty() && BARE_BOOLEAN.matcher(allowed).find()) {
            return new PropertyType(PropertyType.Kind.BOOLEAN, bool, null, null);
        }
        if (quoted.size() >= 2 && LIST_REST.matcher(rest).find()) {
            return quoted.size() == 2 && quoted.contains("true") && quoted.contains("false")
                    ? new PropertyType(PropertyType.Kind.BOOLEAN, bool, null, null)
                    : new PropertyType(PropertyType.Kind.CHOICE, quoted, null, null);
        }
        if (!quoted.isEmpty()) return PropertyType.TEXT;
        Matcher range = RANGE.matcher(allowed);
        if (range.find()) {
            return new PropertyType(PropertyType.Kind.INTEGER, Collections.<String>emptyList(),
                    number(range.group(1)), number(range.group(2)));
        }
        if (INTEGER.matcher(allowed).find()) {
            // The least value is the one that the line names ("equal to 5 or greater"); otherwise 0 for a non-negative
            // integer and for a positive one that may also be 0 ("or 0 to disable limits", "If set to 0"), and 1 for
            // any other positive integer. A comment may say what 0 does in another line than the one of the allowed
            // values ("If set to 0 or removed then it will use as many as possible").
            boolean zero = NON_NEGATIVE.matcher(allowed).find();
            for (String line : comment) zero |= OR_ZERO.matcher(line).find();
            Matcher least = AT_LEAST.matcher(allowed), most = AT_MOST.matcher(allowed);
            Long min = least.find() ? number(least.group(1) != null ? least.group(1) : least.group(2))
                    : zero ? Long.valueOf(0) : POSITIVE.matcher(allowed).find() ? Long.valueOf(1) : null;
            Long max = most.find() ? number(most.group(1)) : null;
            return new PropertyType(PropertyType.Kind.INTEGER, Collections.<String>emptyList(), min, max);
        }
        return PropertyType.TEXT;
    }

    /**
     * The integer that {@code text} is: an optional sign and decimal digits; null for anything else or one too large
     * for a long, which then bounds nothing.
     */
    static Long number(String text) {
        if (text.isEmpty()) return null;
        for (int i = 0; i < text.length(); i++) {
            char c = text.charAt(i);
            if (!(c >= '0' && c <= '9' || i == 0 && (c == '-' || c == '+') && text.length() > 1)) return null;
        }
        try {
            return Long.parseLong(text);
        } catch (NumberFormatException e) {
            return null;
        }
    }
}
