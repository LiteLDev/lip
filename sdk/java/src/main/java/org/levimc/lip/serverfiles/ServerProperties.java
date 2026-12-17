package org.levimc.lip.serverfiles;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** Parsed {@code server.properties} document (prot/lip-sdk.3.scd, "serverfiles"). */
public final class ServerProperties {
    static final String FILE_NAME = "server.properties";

    private static final Pattern ALLOWED = Pattern.compile("^Allowed values:(.*)$", Pattern.CASE_INSENSITIVE);
    private static final Pattern QUOTED = Pattern.compile("\"([^\"]*)\"");
    private static final Pattern LIST_REST = Pattern.compile("^[\\s,.]*(or[\\s,.]*)?$");
    private static final Pattern BARE_BOOLEAN = Pattern.compile("^true,?\\s+(or\\s+)?false\\.?$");
    private static final Pattern RANGE = Pattern.compile(
            "^(?:Integers in the range\\s*)?\\[?\\s*(-?\\d+)\\s*(?:,|-)\\s*(-?\\d+)\\s*\\]?\\.?$", Pattern.CASE_INSENSITIVE);
    private static final Pattern INTEGER = Pattern.compile("\\binteger\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern NON_NEGATIVE = Pattern.compile("\\bnon-negative\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern POSITIVE = Pattern.compile("(?<!non-)\\bpositive\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern OR_ZERO = Pattern.compile("\\b(?:or|set to)\\s+0\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern AT_LEAST = Pattern.compile(
            "\\bat least\\s+(-?\\d+)\\b|(-?\\d+)\\s+or\\s+(?:greater|more|higher|above)\\b", Pattern.CASE_INSENSITIVE);
    private static final Pattern AT_MOST = Pattern.compile(
            "\\b(?:no (?:greater|more|higher) than|at most)\\s+(-?\\d+)\\b", Pattern.CASE_INSENSITIVE);

    private final List<String> lines;
    private final List<ServerProperty> properties;

    private ServerProperties(List<String> lines, List<ServerProperty> properties) {
        this.lines = lines;
        this.properties = properties;
    }

    List<ServerProperty> properties() {
        return Collections.unmodifiableList(properties);
    }

    boolean changed() {
        for (ServerProperty p : properties) if (p.changed()) return true;
        return false;
    }

    static ServerProperties parse(String text) {
        String s = text == null ? "" : text;
        List<String> lines = new ArrayList<>();
        for (int start = 0; start < s.length(); ) {
            int end = s.indexOf('\n', start);
            end = end < 0 ? s.length() : end + 1;
            lines.add(s.substring(start, end));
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
            while (key.startsWith("\uFEFF")) key = key.substring(1);
            properties.add(new ServerProperty(i, trim(key), content.substring(equals + 1),
                    Collections.unmodifiableList(comment), typeOf(comment)));
        }
        return new ServerProperties(lines, properties);
    }

    public String get(String key) {
        ServerProperty p = find(key);
        return p == null ? null : p.value();
    }

    ServerProperty find(String key) {
        for (ServerProperty p : properties) if (p.key().equals(key)) return p;
        return null;
    }

    public void set(String key, String value) throws LipException {
        ServerProperty p = find(key);
        if (p == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "There is no property " + key + ".");
        }
        set(p, value);
    }

    void set(ServerProperty property, String value) throws LipException {
        if (value == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "The value must not be null.");
        }
        String error = property.type().check(value);
        if (error != null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, error);
        }
        property.value = value;
    }

    static void reset(ServerProperty property) {
        property.value = property.original();
    }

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
            return new PropertyType("", PropertyType.Kind.BOOLEAN, bool, null, null);
        }
        if (quoted.size() >= 2 && LIST_REST.matcher(rest).find()) {
            return quoted.size() == 2 && quoted.contains("true") && quoted.contains("false")
                    ? new PropertyType("", PropertyType.Kind.BOOLEAN, bool, null, null)
                    : new PropertyType("", PropertyType.Kind.CHOICE, quoted, null, null);
        }
        if (!quoted.isEmpty()) return PropertyType.TEXT;
        Matcher range = RANGE.matcher(allowed);
        if (range.find()) {
            return new PropertyType("", PropertyType.Kind.INTEGER, Collections.<String>emptyList(),
                    number(range.group(1)), number(range.group(2)));
        }
        if (INTEGER.matcher(allowed).find()) {
            boolean zero = NON_NEGATIVE.matcher(allowed).find();
            for (String line : comment) zero |= OR_ZERO.matcher(line).find();
            Matcher least = AT_LEAST.matcher(allowed), most = AT_MOST.matcher(allowed);
            Long min = least.find() ? number(least.group(1) != null ? least.group(1) : least.group(2))
                    : zero ? Long.valueOf(0) : POSITIVE.matcher(allowed).find() ? Long.valueOf(1) : null;
            Long max = most.find() ? number(most.group(1)) : null;
            return new PropertyType("", PropertyType.Kind.INTEGER, Collections.<String>emptyList(), min, max);
        }
        return PropertyType.TEXT;
    }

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
