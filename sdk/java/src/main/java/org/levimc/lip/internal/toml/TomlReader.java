package org.levimc.lip.internal.toml;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import java.math.BigDecimal;
import java.math.BigInteger;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.Charset;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Reads a TOML file as the JSON value it represents (protocol/lip-protocol.7.scd, "Files"), as lip reads it: TOML 1.0
 * with what lip's reader takes of TOML 1.1 ({@code \e} and {@code \xHH} escapes, inline tables over several lines
 * with a trailing comma, times without seconds). A date-time, a date or a time, and the floats inf and nan, are
 * invalid, and so is a table or an array nested 64 levels below the document, and any U+FFFD in the text. The bytes
 * are decoded as UTF-8, or as UTF-16 or UTF-32 after their byte order mark; text that is not valid UTF-8 and has no
 * byte order mark is invalid. Integers are longs; floats are written as the shortest decimal that reads back as their
 * double.
 *
 * <p>Reading also records where the statements of the document are ({@link Statement}), for {@link TomlPatcher}.
 */
final class TomlReader {
    /** The deepest level of a table or an array below the document that a file may have, exclusive. */
    static final int MAX_DEPTH = 64;
    /** Bounds the recursion of the reader itself; nesting beyond {@link #MAX_DEPTH} fails afterwards. */
    private static final int MAX_NESTING = 1000;

    /** How a table came to be, which decides how it may be extended. */
    private enum Kind { IMPLICIT, HEADER, DOTTED, INLINE, ELEMENT, INLINE_DOTTED }

    private static final class Table {
        final Map<String, Object> vals = new LinkedHashMap<>();
        Kind kind;

        Table(Kind kind) {
            this.kind = kind;
        }
    }

    private static final class Array {
        final List<Object> items = new ArrayList<>();
        final boolean tables;

        Array(boolean tables) {
            this.tables = tables;
        }
    }

    /** A date-time, a date or a time: read, but not a value of a TOML file. */
    private static final Object DATE_TIME = new Object();

    /**
     * A statement of the document: a key/value pair or a table header outside any inline value, with the offsets of
     * the text it spans. {@code end} is after its line break (or the end of the text).
     */
    static final class Statement {
        /** Whether it is a header, and then whether of an array of tables. */
        final boolean header, arrayHeader;
        final List<String> key;
        /** Where its key, or the '[' of its header, starts. */
        final int start;
        /** The value of a key/value pair, from its first character to after its last; -1 for a header. */
        final int valueStart, valueEnd;
        final int end;
        /** Where what precedes it since the statement before (blank lines, comments) starts. */
        final int triviaStart;

        Statement(boolean header, boolean arrayHeader, List<String> key, int start, int valueStart, int valueEnd,
                int end, int triviaStart) {
            this.header = header;
            this.arrayHeader = arrayHeader;
            this.key = key;
            this.start = start;
            this.valueStart = valueStart;
            this.valueEnd = valueEnd;
            this.end = end;
            this.triviaStart = triviaStart;
        }
    }

    private final String s;
    private int i;
    private final Table root = new Table(Kind.HEADER);
    private Table cur = root;
    private int depth;
    private final List<Statement> statements = new ArrayList<>();

    private TomlReader(String s) {
        this.s = s;
    }

    /** Reads a TOML file. */
    static JsonObject parse(byte[] data) {
        return parse(decode(data));
    }

    /** Reads the text of a TOML file. */
    static JsonObject parse(String text) {
        TomlReader r = read(text);
        if (depth(r.root, 0) >= MAX_DEPTH) {
            throw new TomlFormatException("The file is not valid TOML: The maximum depth of " + MAX_DEPTH
                    + " has been exceeded");
        }
        return (JsonObject) convert(r.root, "");
    }

    /** The statements of the text of a TOML file, which {@link #parse(String)} reads. */
    static List<Statement> statements(String text) {
        parse(text);
        return read(text).statements;
    }

    private static TomlReader read(String text) {
        TomlReader r = new TomlReader(text);
        r.document();
        return r;
    }

    /**
     * Decodes a file: after a byte order mark of UTF-16 (little or big endian), UTF-32 (little or big endian) or
     * UTF-8, in that encoding, what cannot be decoded becoming U+FFFD (which the reader then rejects); without one,
     * as strict UTF-8.
     */
    static String decode(byte[] b) {
        int n = b.length;
        if (n >= 2 && (b[0] & 0xFF) == 0xFE && (b[1] & 0xFF) == 0xFF) return utf16(b, 2, true);
        if (n >= 2 && (b[0] & 0xFF) == 0xFF && (b[1] & 0xFF) == 0xFE) {
            if (n < 4 || b[2] != 0 || b[3] != 0) return utf16(b, 2, false);
            return utf32(b, 4, false);
        }
        if (n >= 3 && (b[0] & 0xFF) == 0xEF && (b[1] & 0xFF) == 0xBB && (b[2] & 0xFF) == 0xBF) {
            return replacing(StandardCharsets.UTF_8, b, 3);
        }
        if (n >= 4 && b[0] == 0 && b[1] == 0 && (b[2] & 0xFF) == 0xFE && (b[3] & 0xFF) == 0xFF) return utf32(b, 4, true);
        try {
            return StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(b)).toString();
        } catch (CharacterCodingException e) {
            throw new TomlFormatException("The file is not valid UTF-8 text. Save it with the UTF-8 encoding.", e);
        }
    }

    private static String replacing(Charset charset, byte[] b, int from) {
        try {
            return charset.newDecoder().onMalformedInput(CodingErrorAction.REPLACE)
                    .onUnmappableCharacter(CodingErrorAction.REPLACE)
                    .decode(ByteBuffer.wrap(b, from, b.length - from)).toString();
        } catch (CharacterCodingException e) {
            throw new IllegalStateException(e);
        }
    }

    private static String utf16(byte[] b, int from, boolean bigEndian) {
        StringBuilder out = new StringBuilder();
        List<Character> units = new ArrayList<>();
        for (int k = from; k + 1 < b.length; k += 2) {
            int hi = b[k] & 0xFF, lo = b[k + 1] & 0xFF;
            units.add((char) (bigEndian ? hi << 8 | lo : lo << 8 | hi));
        }
        for (int k = 0; k < units.size(); k++) {
            char u = units.get(k);
            if (Character.isHighSurrogate(u)) {
                if (k + 1 < units.size() && Character.isLowSurrogate(units.get(k + 1))) {
                    out.append(u).append(units.get(++k));
                } else {
                    out.append('�');
                }
            } else if (Character.isLowSurrogate(u)) {
                out.append('�');
            } else {
                out.append(u);
            }
        }
        if ((b.length - from) % 2 != 0) out.append('�');
        return out.toString();
    }

    private static String utf32(byte[] b, int from, boolean bigEndian) {
        StringBuilder out = new StringBuilder();
        int k = from;
        for (; k + 3 < b.length; k += 4) {
            long c = bigEndian
                    ? (long) (b[k] & 0xFF) << 24 | (b[k + 1] & 0xFF) << 16 | (b[k + 2] & 0xFF) << 8 | b[k + 3] & 0xFF
                    : (long) (b[k + 3] & 0xFF) << 24 | (b[k + 2] & 0xFF) << 16 | (b[k + 1] & 0xFF) << 8 | b[k] & 0xFF;
            if (c > 0x10FFFF || c >= 0xD800 && c <= 0xDFFF) out.append('�');
            else out.appendCodePoint((int) c);
        }
        if (k < b.length) out.append('�');
        return out.toString();
    }

    /** The deepest level of a table or an array at or below {@code v}, which is at level {@code level}. */
    private static int depth(Object v, int level) {
        int deepest = -1;
        if (v instanceof Table) {
            deepest = level;
            for (Object m : ((Table) v).vals.values()) deepest = Math.max(deepest, depth(m, level + 1));
        } else if (v instanceof Array) {
            deepest = level;
            for (Object m : ((Array) v).items) deepest = Math.max(deepest, depth(m, level + 1));
        }
        return deepest;
    }

    // --- errors and positions ---

    private TomlFormatException errorAt(int pos, String message) {
        int line = 1, col = 1;
        for (int j = 0; j < pos && j < s.length(); j++) {
            if (s.charAt(j) == '\n') {
                line++;
                col = 1;
            } else {
                col++;
            }
        }
        return new TomlFormatException("The file is not valid TOML: (" + line + "," + col + ") : error : " + message);
    }

    private TomlFormatException error(String message) {
        return errorAt(i, message);
    }

    private boolean eof() {
        return i >= s.length();
    }

    /** The character at the position, or -1 at the end. */
    private int peek() {
        return i < s.length() ? s.charAt(i) : -1;
    }

    private int peekAt(int n) {
        return i + n < s.length() ? s.charAt(i + n) : -1;
    }

    private static String show(int c) {
        return c < 0 ? "<eof>" : String.valueOf((char) c);
    }

    private void skipWS() {
        while (i < s.length() && (s.charAt(i) == ' ' || s.charAt(i) == '\t')) i++;
    }

    /** Consumes a line break (LF or CRLF); whether there was one. A CR without LF is an error. */
    private boolean newline() {
        int c = peek();
        if (c == '\n') {
            i++;
            return true;
        }
        if (c == '\r') {
            if (peekAt(1) == '\n') {
                i += 2;
                return true;
            }
            throw error("Invalid \\r not followed by \\n");
        }
        return false;
    }

    /** A character that TOML allows in no string or comment, other than as a line break. */
    private static boolean isControl(int c) {
        return c < 0x20 && c != '\t' || c == 0x7F;
    }

    private void comment() {
        if (peek() != '#') return;
        i++;
        while (!eof()) {
            char c = s.charAt(i);
            if (c == '\n' || c == '\r' && peekAt(1) == '\n') return;
            if (isControl(c)) throw error(String.format("Invalid control character U+%04X in comment", (int) c));
            i++;
        }
    }

    private void endOfLine() {
        skipWS();
        comment();
        if (eof()) return;
        if (!newline()) throw error("Unexpected token found `" + show(peek()) + "` while expecting token `newline`");
    }

    // --- the document ---

    private void document() {
        // A byte order mark that decoding left is skipped, and U+FFFD anywhere is an error.
        if (peek() == 0xFEFF) i++;
        int bad = s.indexOf('�');
        if (bad >= 0) throw errorAt(bad, "Invalid UTF-16 surrogate sequence in TOML input.");
        int previousEnd = 0;
        while (true) {
            skipWS();
            if (eof()) return;
            if (newline()) continue;
            if (peek() == '#') {
                comment();
                continue;
            }
            int start = i;
            if (peek() == '[') {
                boolean array = peekAt(1) == '[';
                List<String> key = header();
                endOfLine();
                statements.add(new Statement(true, array, key, start, -1, -1, i, previousEnd));
            } else {
                int[] value = new int[2];
                List<String> key = keyValue(cur, value);
                endOfLine();
                statements.add(new Statement(false, false, key, start, value[0], value[1], i, previousEnd));
            }
            previousEnd = i;
        }
    }

    private static boolean isBareKeyChar(int c) {
        return c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-';
    }

    /** A dotted key: simple keys separated by '.', with white space around the dots. */
    private List<String> key() {
        List<String> parts = new ArrayList<>();
        while (true) {
            skipWS();
            int c = peek();
            String k;
            if (c == '"') {
                if (peekAt(1) == '"' && peekAt(2) == '"') throw error("A multi-line string cannot be a key");
                k = basicString();
            } else if (c == '\'') {
                if (peekAt(1) == '\'' && peekAt(2) == '\'') throw error("A multi-line string cannot be a key");
                k = literalString();
            } else if (isBareKeyChar(c)) {
                int start = i;
                while (!eof() && isBareKeyChar(s.charAt(i))) i++;
                k = s.substring(start, i);
            } else if (c == -1) {
                throw error("Expecting a key instead of <eof>");
            } else {
                throw error("Unexpected token [" + show(c) + "] found");
            }
            parts.add(k);
            skipWS();
            if (peek() != '.') return parts;
            i++;
        }
    }

    private static String dotted(List<String> parts) {
        return String.join(".", parts);
    }

    /** Reads a [table] or [[array of tables]] header and makes its table the current one. */
    private List<String> header() {
        int start = i;
        i++;
        boolean array = false;
        if (peek() == '[') {
            array = true;
            i++;
        }
        List<String> parts = key();
        skipWS();
        if (peek() != ']') throw error("Expecting `]` to close the table header");
        i++;
        if (array) {
            if (peek() != ']') throw error("Expecting `]]` to close the array of tables header");
            i++;
        }
        TomlFormatException redefined = errorAt(start, "The key `" + dotted(parts)
                + "` is already defined and cannot be redefined");
        Table t = root;
        for (String k : parts.subList(0, parts.size() - 1)) {
            Object v = t.vals.get(k);
            if (v == null) {
                Table n = new Table(Kind.IMPLICIT);
                t.vals.put(k, n);
                t = n;
            } else if (v instanceof Table) {
                if (((Table) v).kind == Kind.INLINE) throw redefined;
                t = (Table) v;
            } else if (v instanceof Array && ((Array) v).tables) {
                List<Object> items = ((Array) v).items;
                t = (Table) items.get(items.size() - 1);
            } else {
                throw redefined;
            }
        }
        String last = parts.get(parts.size() - 1);
        Object v = t.vals.get(last);
        if (array) {
            Table element = new Table(Kind.ELEMENT);
            if (v == null) {
                Array a = new Array(true);
                a.items.add(element);
                t.vals.put(last, a);
            } else if (v instanceof Array && ((Array) v).tables) {
                ((Array) v).items.add(element);
            } else {
                throw redefined;
            }
            cur = element;
            return parts;
        }
        if (v == null) {
            Table n = new Table(Kind.HEADER);
            t.vals.put(last, n);
            cur = n;
            return parts;
        }
        if (v instanceof Table && ((Table) v).kind == Kind.IMPLICIT) {
            ((Table) v).kind = Kind.HEADER;
            cur = (Table) v;
            return parts;
        }
        throw redefined;
    }

    /** Reads a key/value pair into {@code t}; {@code value} gets the offsets of its value. */
    private List<String> keyValue(Table t, int[] value) {
        int start = i;
        List<String> parts = key();
        skipWS();
        if (peek() != '=') {
            throw error("Expecting `=` after a key instead of " + (eof() ? "<eof>" : "`" + show(peek()) + "`"));
        }
        i++;
        skipWS();
        value[0] = i;
        Object v = value();
        value[1] = i;
        TomlFormatException redefined = errorAt(start, "The key `" + dotted(parts)
                + "` is already defined and cannot be redefined");
        // A [header] may define a table that dotted keys of an element of an array of tables created.
        Kind dottedKind = t.kind == Kind.ELEMENT ? Kind.IMPLICIT
                : t.kind == Kind.INLINE || t.kind == Kind.INLINE_DOTTED ? Kind.INLINE_DOTTED : Kind.DOTTED;
        for (String k : parts.subList(0, parts.size() - 1)) {
            Object m = t.vals.get(k);
            if (m == null) {
                Table n = new Table(dottedKind);
                t.vals.put(k, n);
                t = n;
                continue;
            }
            if (!(m instanceof Table)) throw redefined;
            Table x = (Table) m;
            if (x.kind == Kind.IMPLICIT) x.kind = dottedKind;
            else if (x.kind != Kind.DOTTED && x.kind != Kind.INLINE_DOTTED) throw redefined;
            t = x;
        }
        String last = parts.get(parts.size() - 1);
        if (t.vals.containsKey(last)) throw redefined;
        t.vals.put(last, v);
        return parts;
    }

    /** Skips white space, line breaks and comments, as arrays and inline tables allow between their items. */
    private void skipBlank() {
        while (true) {
            skipWS();
            comment();
            if (!newline()) return;
        }
    }

    private Object value() {
        int c = peek();
        if (c == '"') return peekAt(1) == '"' && peekAt(2) == '"' ? multilineBasicString() : basicString();
        if (c == '\'') return peekAt(1) == '\'' && peekAt(2) == '\'' ? multilineLiteralString() : literalString();
        if (c == '[') return array();
        if (c == '{') return inlineTable();
        if (c == -1) throw error("Unexpected <eof> for a value");
        return scalar();
    }

    private void enter() {
        if (++depth > MAX_NESTING) throw error("The document nests arrays or inline tables too deeply");
    }

    private Array array() {
        enter();
        try {
            i++;
            Array a = new Array(false);
            while (true) {
                skipBlank();
                if (peek() == ']') {
                    i++;
                    return a;
                }
                if (peek() == ',') throw error("Unexpected token `,` for a value");
                a.items.add(value());
                skipBlank();
                int c = peek();
                if (c == ',') {
                    i++;
                } else if (c == ']') {
                    i++;
                    return a;
                } else if (c == -1) {
                    throw error("Unexpected <eof> while parsing an array");
                } else {
                    throw error("Unexpected token `" + show(c) + "` while parsing an array. Expecting `,` or `]`");
                }
            }
        } finally {
            depth--;
        }
    }

    private Table inlineTable() {
        enter();
        try {
            i++;
            Table t = new Table(Kind.INLINE);
            int[] ignored = new int[2];
            while (true) {
                skipBlank();
                if (peek() == '}') {
                    i++;
                    freeze(t);
                    return t;
                }
                if (peek() == ',') {
                    throw error("Unexpected token `Comma` while parsing inline table. Expecting a bare key or string"
                            + " instead of `,`");
                }
                keyValue(t, ignored);
                skipBlank();
                int c = peek();
                if (c == ',') {
                    i++;
                } else if (c == '}') {
                    i++;
                    freeze(t);
                    return t;
                } else if (c == -1) {
                    throw error("Unexpected <eof> while parsing an inline table");
                } else {
                    throw error("Unexpected token `" + show(c) + "` while parsing an inline table. Expecting `,` or"
                            + " `}`");
                }
            }
        } finally {
            depth--;
        }
    }

    /** Marks the tables that dotted keys of a read inline table created as part of it. */
    private static void freeze(Table t) {
        for (Object v : t.vals.values()) {
            if (v instanceof Table && ((Table) v).kind == Kind.INLINE_DOTTED) {
                ((Table) v).kind = Kind.INLINE;
                freeze((Table) v);
            }
        }
    }

    // --- strings ---

    /** Reads the escape sequence after a backslash of a basic string. */
    private void escape(StringBuilder b) {
        int start = i - 1;
        int c = peek();
        i++;
        switch (c) {
            case 'b': b.append('\b'); return;
            case 't': b.append('\t'); return;
            case 'n': b.append('\n'); return;
            case 'f': b.append('\f'); return;
            case 'r': b.append('\r'); return;
            case 'e': b.append('\u001B'); return;
            case '"': b.append('"'); return;
            case '\\': b.append('\\'); return;
            case 'x': case 'u': case 'U': {
                int n = c == 'x' ? 2 : c == 'u' ? 4 : 8;
                if (i + n > s.length()) throw errorAt(start, "Invalid End-Of-File found on string literal");
                long v = 0;
                for (int j = 0; j < n; j++) {
                    int d = Character.digit(s.charAt(i + j), 16);
                    if (d < 0 || s.charAt(i + j) > 0x7F) {
                        throw errorAt(start, "Invalid hexadecimal digit `" + s.charAt(i + j) + "` in escape sequence");
                    }
                    v = v * 16 + d;
                }
                i += n;
                if (v > 0x10FFFF || v >= 0xD800 && v <= 0xDFFF) {
                    throw errorAt(start, "Invalid Unicode scalar value [" + Long.toHexString(v).toUpperCase() + "]");
                }
                b.appendCodePoint((int) v);
                return;
            }
            case -1:
                throw errorAt(start, "Invalid End-Of-File found on string literal");
            default:
                throw errorAt(start, "Unexpected escape character [" + show(c) + "] in string. Only b t n f r e \\ \""
                        + " xHH u0000-uFFFF U00000000-UFFFFFFFF are allowed");
        }
    }

    private String basicString() {
        i++;
        StringBuilder b = new StringBuilder();
        while (true) {
            if (eof()) throw error("Invalid End-Of-File found on string literal");
            char c = s.charAt(i);
            if (c == '"') {
                i++;
                return b.toString();
            } else if (c == '\\') {
                i++;
                escape(b);
            } else if (c == '\n' || c == '\r') {
                throw error("Invalid newline in a single-line string");
            } else if (isControl(c)) {
                throw error("Invalid control character found in string");
            } else {
                b.append(c);
                i++;
            }
        }
    }

    private String literalString() {
        i++;
        int start = i;
        while (true) {
            if (eof()) throw error("Invalid End-Of-File found on string literal");
            char c = s.charAt(i);
            if (c == '\'') {
                String v = s.substring(start, i);
                i++;
                return v;
            }
            if (c == '\n' || c == '\r') throw error("Invalid newline in a single-line string");
            if (isControl(c)) throw error("Invalid control character found in string");
            i++;
        }
    }

    /**
     * A run of quote characters {@code q} inside a multi-line string: three or more close it, those beyond three (at
     * most two) belonging to it; whether the string ended.
     */
    private boolean closingQuotes(char q, StringBuilder b) {
        int n = 0;
        while (i + n < s.length() && s.charAt(i + n) == q) n++;
        if (n < 3) {
            for (int k = 0; k < n; k++) b.append(q);
            i += n;
            return false;
        }
        if (n > 5) throw errorAt(i + 5, "Unexpected token found `" + q + "` while expecting token `newline`");
        for (int k = 0; k < n - 3; k++) b.append(q);
        i += n;
        return true;
    }

    private void lineBreak(StringBuilder b) {
        if (peek() == '\n') {
            b.append('\n');
            i++;
        } else if (peek() == '\r') {
            if (peekAt(1) != '\n') throw error("Invalid \\r not followed by \\n");
            b.append("\r\n");
            i += 2;
        }
    }

    private void skipFirstNewline() {
        if (peek() == '\n') i++;
        else if (peek() == '\r' && peekAt(1) == '\n') i += 2;
    }

    private String multilineBasicString() {
        i += 3;
        skipFirstNewline();
        StringBuilder b = new StringBuilder();
        while (true) {
            if (eof()) throw error("Invalid End-Of-File found on string literal");
            char c = s.charAt(i);
            if (c == '"') {
                if (closingQuotes('"', b)) return b.toString();
            } else if (c == '\\') {
                // A line-ending backslash removes the white space and line breaks after it. As lip reads it, a
                // backslash followed by a space needs one more white space character or line break after the first
                // line break.
                int after = peekAt(1);
                if (after == ' ' || after == '\t' || after == '\n' || after == '\r') {
                    int start = i;
                    i++;
                    skipWS();
                    boolean ok = newline();
                    int next = peek();
                    if (!ok || after == ' ' && next != ' ' && next != '\t' && next != '\n' && next != '\r') {
                        throw errorAt(start, "Invalid escape `\\`. It must skip at least one line.");
                    }
                    do {
                        skipWS();
                    } while (newline());
                    continue;
                }
                i++;
                escape(b);
            } else if (c == '\n' || c == '\r') {
                lineBreak(b);
            } else if (isControl(c)) {
                throw error("Invalid control character found in string");
            } else {
                b.append(c);
                i++;
            }
        }
    }

    private String multilineLiteralString() {
        i += 3;
        skipFirstNewline();
        StringBuilder b = new StringBuilder();
        while (true) {
            if (eof()) throw error("Invalid End-Of-File found on string literal");
            char c = s.charAt(i);
            if (c == '\'') {
                if (closingQuotes('\'', b)) return b.toString();
            } else if (c == '\n' || c == '\r') {
                lineBreak(b);
            } else if (isControl(c)) {
                throw error("Invalid control character found in string");
            } else {
                b.append(c);
                i++;
            }
        }
    }

    // --- scalars ---

    private static boolean isScalarChar(int c) {
        return isBareKeyChar(c) || c == '+' || c == '.' || c == ':';
    }

    private static boolean isDigit(int c) {
        return c >= '0' && c <= '9';
    }

    /** Reads a boolean, a number or a date-time. */
    private Object scalar() {
        int start = i;
        while (!eof() && isScalarChar(s.charAt(i))) i++;
        // A date and a time may be separated by a space.
        if (i - start == 10 && peek() == ' ' && i + 3 < s.length() && isDigit(s.charAt(i + 1))
                && isDigit(s.charAt(i + 2)) && s.charAt(i + 3) == ':' && isLocalDate(s.substring(start, i))) {
            i++;
            while (!eof() && isScalarChar(s.charAt(i))) i++;
        }
        String tok = s.substring(start, i);
        if (tok.isEmpty()) throw error("Unexpected token `" + show(peek()) + "` for a value");
        switch (tok) {
            case "true": return Boolean.TRUE;
            case "false": return Boolean.FALSE;
            case "inf": case "+inf": return Double.POSITIVE_INFINITY;
            case "-inf": return Double.NEGATIVE_INFINITY;
            case "nan": case "+nan": case "-nan": return Double.NaN;
            default:
        }
        Object integer = integer(tok, start);
        if (integer != null) return integer;
        if (isFloat(tok)) return Double.parseDouble(tok.replace("_", ""));
        if (isDateTime(tok)) return DATE_TIME;
        throw errorAt(start, "Unexpected token `" + tok + "` for a value");
    }

    /** Whether {@code s} is digits separated by single underscores, each between two digits. */
    private static boolean underscoredDigits(String s, int radix) {
        if (s.isEmpty()) return false;
        boolean prevDigit = false;
        for (int k = 0; k < s.length(); k++) {
            char c = s.charAt(k);
            if (c < 0x80 && Character.digit(c, radix) >= 0) {
                prevDigit = true;
            } else if (c == '_' && prevDigit && k + 1 < s.length()) {
                prevDigit = false;
            } else {
                return false;
            }
        }
        return prevDigit;
    }

    /** An integer token as a Long, or null when {@code tok} is not one. */
    private Long integer(String tok, int start) {
        if (tok.length() > 2 && tok.charAt(0) == '0' && "xob".indexOf(tok.charAt(1)) >= 0) {
            int radix = tok.charAt(1) == 'x' ? 16 : tok.charAt(1) == 'o' ? 8 : 2;
            if (!underscoredDigits(tok.substring(2), radix)) return null;
            // As many digits as 64 bits have, read as an unsigned 64-bit integer cast to a signed one.
            String digits = tok.substring(2).replace("_", "");
            int max = radix == 16 ? 16 : radix == 8 ? 21 : 64;
            if (digits.length() > max) throw errorAt(start, "Invalid size of integer `" + tok + "`");
            BigInteger u = new BigInteger(digits, radix);
            if (u.bitLength() > 64) throw errorAt(start, "Unable to parse integer `" + tok + "`");
            return u.longValue();
        }
        String body = tok.startsWith("+") || tok.startsWith("-") ? tok.substring(1) : tok;
        if (!underscoredDigits(body, 10)) return null;
        if (body.length() > 1 && body.charAt(0) == '0') {
            throw errorAt(start, "Unexpected leading zero (`0`) for integer `" + tok + "`");
        }
        BigInteger n = new BigInteger(tok.replace("_", "").replace("+", ""));
        if (n.bitLength() > 63) throw errorAt(start, "Unable to parse integer `" + tok + "`");
        return n.longValue();
    }

    /** Whether a token is a float other than inf and nan: an integer part, then a fraction, an exponent or both. */
    private static boolean isFloat(String tok) {
        String t = tok.startsWith("+") || tok.startsWith("-") ? tok.substring(1) : tok;
        int intEnd = indexOfAny(t, ".eE", 0);
        if (intEnd <= 0) return false;
        String intPart = t.substring(0, intEnd);
        if (!underscoredDigits(intPart, 10) || intPart.length() > 1 && intPart.charAt(0) == '0') return false;
        String rest = t.substring(intEnd);
        if (rest.charAt(0) == '.') {
            int end = indexOfAny(rest, "eE", 0);
            if (end < 0) end = rest.length();
            if (!underscoredDigits(rest.substring(1, end), 10)) return false;
            rest = rest.substring(end);
            if (rest.isEmpty()) return true;
        }
        String exp = rest.substring(1);
        if (!exp.isEmpty() && (exp.charAt(0) == '+' || exp.charAt(0) == '-')) exp = exp.substring(1);
        return underscoredDigits(exp, 10);
    }

    private static int indexOfAny(String s, String chars, int from) {
        for (int k = from; k < s.length(); k++) if (chars.indexOf(s.charAt(k)) >= 0) return k;
        return -1;
    }

    private static boolean allDigits(String s) {
        if (s.isEmpty()) return false;
        for (int k = 0; k < s.length(); k++) if (!isDigit(s.charAt(k))) return false;
        return true;
    }

    /** Whether {@code s} is a valid YYYY-MM-DD. */
    private static boolean isLocalDate(String s) {
        if (s.length() != 10 || s.charAt(4) != '-' || s.charAt(7) != '-' || !allDigits(s.substring(0, 4))
                || !allDigits(s.substring(5, 7)) || !allDigits(s.substring(8))) {
            return false;
        }
        int year = Integer.parseInt(s.substring(0, 4)), month = Integer.parseInt(s.substring(5, 7));
        int day = Integer.parseInt(s.substring(8));
        if (year < 1 || month < 1 || month > 12 || day < 1) return false;
        int days = new int[] {31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31}[month - 1];
        if (month == 2 && year % 4 == 0 && (year % 100 != 0 || year % 400 == 0)) days = 29;
        return day <= days;
    }

    /** Whether {@code s} is a valid HH:MM, HH:MM:SS or HH:MM:SS.fraction. */
    private static boolean isLocalTime(String s) {
        if (s.length() < 5 || s.charAt(2) != ':' || !allDigits(s.substring(0, 2)) || !allDigits(s.substring(3, 5))) {
            return false;
        }
        if (Integer.parseInt(s.substring(0, 2)) > 23 || Integer.parseInt(s.substring(3, 5)) > 59) return false;
        String rest = s.substring(5);
        if (rest.isEmpty()) return true;
        if (rest.length() < 3 || rest.charAt(0) != ':' || !allDigits(rest.substring(1, 3))
                || Integer.parseInt(rest.substring(1, 3)) > 59) {
            return false;
        }
        rest = rest.substring(3);
        return rest.isEmpty() || rest.charAt(0) == '.' && allDigits(rest.substring(1));
    }

    /** Whether a token is an offset date-time, a local date-time, a local date or a local time. */
    private static boolean isDateTime(String tok) {
        if (isLocalTime(tok)) return true;
        if (tok.length() < 10 || !isLocalDate(tok.substring(0, 10))) return false;
        String rest = tok.substring(10);
        if (rest.isEmpty()) return true;
        if (rest.charAt(0) != 'T' && rest.charAt(0) != 't' && rest.charAt(0) != ' ') return false;
        rest = rest.substring(1);
        if (rest.endsWith("Z") || rest.endsWith("z")) {
            rest = rest.substring(0, rest.length() - 1);
        } else if (rest.length() > 6 && (rest.charAt(rest.length() - 6) == '+' || rest.charAt(rest.length() - 6) == '-')) {
            String off = rest.substring(rest.length() - 5);
            if (off.charAt(2) != ':' || !allDigits(off.substring(0, 2)) || !allDigits(off.substring(3))
                    || Integer.parseInt(off.substring(0, 2)) > 23 || Integer.parseInt(off.substring(3)) > 59) {
                return false;
            }
            rest = rest.substring(0, rest.length() - 6);
        }
        return isLocalTime(rest);
    }

    // --- the JSON value ---

    private static String name(String key) {
        return key.isEmpty() ? "the document" : "'" + key + "'";
    }

    private static JsonElement convert(Object v, String key) {
        if (v instanceof Table) {
            JsonObject o = new JsonObject();
            for (Map.Entry<String, Object> e : ((Table) v).vals.entrySet()) {
                o.add(e.getKey(), convert(e.getValue(), key.isEmpty() ? e.getKey() : key + "." + e.getKey()));
            }
            return o;
        }
        if (v instanceof Array) {
            JsonArray a = new JsonArray();
            List<Object> items = ((Array) v).items;
            for (int k = 0; k < items.size(); k++) a.add(convert(items.get(k), key + "[" + k + "]"));
            return a;
        }
        if (v instanceof String) return new JsonPrimitive((String) v);
        if (v instanceof Boolean) return new JsonPrimitive((Boolean) v);
        if (v instanceof Long) return new JsonPrimitive((Long) v);
        if (v instanceof Double) {
            double d = (Double) v;
            if (Double.isInfinite(d) || Double.isNaN(d)) {
                throw new TomlFormatException("The value of " + name(key) + " is inf or nan, which JSON cannot"
                        + " represent. Quote it if it is meant as text.");
            }
            return new JsonPrimitive(new BigDecimal(formatDouble(d)));
        }
        throw new TomlFormatException("The value of " + name(key) + " is a date or a time, which lip does not read."
                + " Quote it if it is meant as text.");
    }

    /**
     * A finite double as lip writes it in JSON: the shortest text that reads back as it, in fixed notation when the
     * decimal exponent is from -4 to 16 (0.0001, 10000000000000000), else as d.dddE+XX (1E-05, 1E+17).
     */
    static String formatDouble(double f) {
        if (f == 0) return 1 / f < 0 ? "-0" : "0";
        BigDecimal bd = new BigDecimal(Double.toString(Math.abs(f))).stripTrailingZeros();
        String digits = bd.unscaledValue().toString();
        int scale = digits.length() - bd.scale(); // value = 0.digits × 10^scale
        StringBuilder out = new StringBuilder();
        if (f < 0) out.append('-');
        if (scale > 17 || scale < -3) {
            out.append(digits.charAt(0));
            if (digits.length() > 1) out.append('.').append(digits, 1, digits.length());
            int e = scale - 1;
            out.append('E').append(e < 0 ? '-' : '+');
            if (Math.abs(e) < 10) out.append('0');
            return out.append(Math.abs(e)).toString();
        }
        if (scale <= 0) {
            out.append("0.");
            for (int k = 0; k < -scale; k++) out.append('0');
            return out.append(digits).toString();
        }
        if (digits.length() <= scale) {
            out.append(digits);
            for (int k = digits.length(); k < scale; k++) out.append('0');
            return out.toString();
        }
        return out.append(digits, 0, scale).append('.').append(digits, scale, digits.length()).toString();
    }
}
