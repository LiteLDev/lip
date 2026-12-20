package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import java.math.BigDecimal;
import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/**
 * Templates of package files (protocol/lip.toml.5.scd, "Templates"): the subset of the Scriban language that package files
 * use, rendered as lip renders it.
 *
 * <ul>
 * <li>Text outside code blocks is copied as it is; {@code {%{ … }%}} is a raw block whose content is copied (with more {@code %}, as {@code {%%{ … }%%}}, it may hold {@code }%}}).</li>
 * <li>A code block {@code {{ … }}} (one that is not closed runs to the end of the template) has statements separated
 * by line breaks or {@code ;}, and {@code #} comments; whitespace control {@code {{-}}/{@code -}}} (all white space)
 * and {@code {{~}}/{@code ~}}} (spaces and tabs, and one line break after) works as in Scriban.</li>
 * <li>A statement is a variable ({@code name}; {@code $name} is always null), {@code true}, {@code false},
 * {@code null}, a string literal ({@code "…"}, {@code '…'}, {@code `…`}) or an integer, followed by any number of
 * {@code .member} and {@code [index]} accessors. Variables and members are looked up case-sensitively; a missing one
 * is null, which renders as ""; {@code size} of a string or an array is its length; arrays take negative indexes;
 * a member of null is an error. An object or an array renders as a Scriban literal ({@code {name: "N", x: [1]}});
 * a number as .NET's decimal of its literal does ({@code 1.50}, {@code 1e3} is {@code 1000}).</li>
 * </ul>
 *
 * Anything else (operators, pipes, functions, control flow, built-in objects) is rejected. Failures are
 * {@link IllegalArgumentException}.
 */
public final class PackageTemplates {
    private PackageTemplates() {
    }

    /** {@code template} rendered with the members of {@code model} as variables. */
    public static String render(String template, JsonObject model) {
        StringBuilder out = new StringBuilder();
        int i = 0;
        char rightTrim = 0;
        while (true) {
            int next = findTag(template, i);
            boolean raw = next >= 0 && template.charAt(next + 1) == '%';
            String text = template.substring(i, next < 0 ? template.length() : next);
            text = trimLeft(text, rightTrim);
            rightTrim = 0;
            if (next >= 0 && !raw && next + 2 < template.length()
                    && (template.charAt(next + 2) == '-' || template.charAt(next + 2) == '~')) {
                text = trimRight(text, template.charAt(next + 2));
            }
            out.append(text);
            if (next < 0) return out.toString();
            if (raw) {
                // An escape block: "{" and n '%' and "{", up to "}" and n '%' and "}", as Scriban reads it.
                int n = 1;
                while (template.charAt(next + 1 + n) == '%') n++;
                int start = next + 2 + n;
                StringBuilder close = new StringBuilder("}");
                for (int c = 0; c < n; c++) close.append('%');
                close.append('}');
                int k = template.indexOf(close.toString(), start);
                if (k < 0) return out.append(template, start, template.length()).toString();
                out.append(template, start, k);
                i = k + close.length();
                continue;
            }
            int start = next + 2;
            if (start < template.length() && (template.charAt(start) == '-' || template.charAt(start) == '~')) start++;
            int close = findCodeEnd(template, start);
            String code;
            if (close < 0) {
                code = template.substring(start);
                i = template.length();
            } else {
                code = template.substring(start, close);
                i = close + 2;
                int n = code.length();
                if (n > 0 && (code.charAt(n - 1) == '-' || code.charAt(n - 1) == '~')) {
                    rightTrim = code.charAt(n - 1);
                    code = code.substring(0, n - 1);
                }
            }
            evalCode(out, code, model);
            if (close < 0) return out.toString();
        }
    }

    /**
     * {@code value} with each string rendered as a template, with the members of {@code model} as variables:
     * how a package file is read (protocol/lip.toml.5.scd, "Templates"), with its own top-level members as {@code model}.
     */
    public static JsonElement render(JsonElement value, JsonObject model) {
        if (value.isJsonPrimitive() && value.getAsJsonPrimitive().isString()) {
            return new JsonPrimitive(render(value.getAsString(), model));
        }
        if (value.isJsonArray()) {
            JsonArray out = new JsonArray();
            for (JsonElement e : value.getAsJsonArray()) out.add(render(e, model));
            return out;
        }
        if (value.isJsonObject()) {
            JsonObject out = new JsonObject();
            for (Map.Entry<String, JsonElement> e : value.getAsJsonObject().entrySet()) {
                out.add(e.getKey(), render(e.getValue(), model));
            }
            return out;
        }
        return value;
    }

    /** A package file as written with its templates rendered, its top-level members as the variables. */
    public static JsonObject renderDocument(JsonObject written) {
        return render(written, written).getAsJsonObject();
    }

    /** The index of the next "{{", or "{" followed by one or more "%" and "{", at or after {@code i}; or -1. */
    private static int findTag(String s, int i) {
        for (int j = i; j + 1 < s.length(); j++) {
            if (s.charAt(j) != '{') continue;
            if (s.charAt(j + 1) == '{') return j;
            int k = j + 1;
            while (k < s.length() && s.charAt(k) == '%') k++;
            if (k > j + 1 && k < s.length() && s.charAt(k) == '{') return j;
        }
        return -1;
    }

    /** The index of the "}}" closing the code that starts at {@code i}, skipping strings and comments; or -1. */
    private static int findCodeEnd(String s, int i) {
        for (int j = i; j < s.length(); j++) {
            char c = s.charAt(j);
            if (c == '"' || c == '\'' || c == '`') {
                j = skipString(s, j);
                if (j < 0) return -1;
            } else if (c == '#') {
                while (j + 1 < s.length() && s.charAt(j + 1) != '\n'
                        && !(s.charAt(j + 1) == '}' && j + 2 < s.length() && s.charAt(j + 2) == '}')) {
                    j++;
                }
            } else if (c == '}' && j + 1 < s.length() && s.charAt(j + 1) == '}') {
                return j;
            }
        }
        return -1;
    }

    /** The index of the quote closing the literal that starts at {@code s[i]}, or -1. */
    private static int skipString(String s, int i) {
        char q = s.charAt(i);
        for (int j = i + 1; j < s.length(); j++) {
            if (s.charAt(j) == '\\' && q != '`') {
                j++;
                continue;
            }
            if (s.charAt(j) == q) return j;
        }
        return -1;
    }

    /** White space as .NET's char.IsWhiteSpace tells it: the Unicode White_Space characters. */
    private static boolean isSpace(int c) {
        if (c <= 0xFF) return c >= '\t' && c <= '\r' || c == ' ' || c == 0x85 || c == 0xA0;
        return Character.isSpaceChar(c);
    }

    private static boolean isInlineSpace(int c) {
        return c != '\n' && c != '\r' && isSpace(c);
    }

    private static String trimLeft(String text, char mode) {
        int k = 0;
        if (mode == '-') {
            while (k < text.length() && isSpace(text.codePointAt(k))) k += Character.charCount(text.codePointAt(k));
            return text.substring(k);
        }
        if (mode == '~') {
            while (k < text.length() && isInlineSpace(text.codePointAt(k))) k += Character.charCount(text.codePointAt(k));
            text = text.substring(k);
            if (text.startsWith("\r\n")) return text.substring(2);
            if (text.startsWith("\n")) return text.substring(1);
        }
        return text;
    }

    private static String trimRight(String text, char mode) {
        int k = text.length();
        if (mode == '-') {
            while (k > 0 && isSpace(text.codePointBefore(k))) k -= Character.charCount(text.codePointBefore(k));
        } else if (mode == '~') {
            while (k > 0 && isInlineSpace(text.codePointBefore(k))) k -= Character.charCount(text.codePointBefore(k));
        }
        return text.substring(0, k);
    }

    // --- lexer ---

    private enum Tok { IDENT, LOCAL, STRING, INT, DOT, LBRACK, RBRACK, MINUS, SEP, OTHER }

    private static final class Token {
        final Tok kind;
        final String text;

        Token(Tok kind, String text) {
            this.kind = kind;
            this.text = text;
        }
    }

    private static List<Token> lex(String code) {
        List<Token> toks = new ArrayList<>();
        for (int i = 0; i < code.length(); ) {
            char c = code.charAt(i);
            if (c == '\n' || c == ';') {
                toks.add(new Token(Tok.SEP, ""));
                i++;
            } else if (c == ' ' || c == '\t' || c == '\r') {
                i++;
            } else if (c == '#') {
                while (i < code.length() && code.charAt(i) != '\n') i++;
            } else if (c == '.') {
                toks.add(new Token(Tok.DOT, "."));
                i++;
            } else if (c == '[') {
                toks.add(new Token(Tok.LBRACK, "["));
                i++;
            } else if (c == ']') {
                toks.add(new Token(Tok.RBRACK, "]"));
                i++;
            } else if (c == '-') {
                toks.add(new Token(Tok.MINUS, "-"));
                i++;
            } else if (c == '"' || c == '\'' || c == '`') {
                int end = skipString(code, i);
                if (end < 0) throw failure("unterminated string literal");
                toks.add(new Token(Tok.STRING, unquote(code.substring(i + 1, end), c)));
                i = end + 1;
            } else if (isIdentStart(c)) {
                int j = i + 1;
                while (j < code.length() && isIdentPart(code.charAt(j))) j++;
                toks.add(new Token(Tok.IDENT, code.substring(i, j)));
                i = j;
            } else if (c == '$' && i + 1 < code.length() && isIdentStart(code.charAt(i + 1))) {
                int j = i + 2;
                while (j < code.length() && isIdentPart(code.charAt(j))) j++;
                toks.add(new Token(Tok.LOCAL, code.substring(i + 1, j)));
                i = j;
            } else if (c >= '0' && c <= '9') {
                int j = i + 1;
                while (j < code.length() && code.charAt(j) >= '0' && code.charAt(j) <= '9') j++;
                if (j < code.length() && (code.charAt(j) == '.' && j + 1 < code.length() && code.charAt(j + 1) >= '0'
                        && code.charAt(j + 1) <= '9' || isIdentStart(code.charAt(j)))) {
                    throw unsupported("number literal " + code.substring(i));
                }
                toks.add(new Token(Tok.INT, code.substring(i, j)));
                i = j;
            } else {
                int n = Character.charCount(code.codePointAt(i));
                toks.add(new Token(Tok.OTHER, code.substring(i, i + n)));
                i += n;
            }
        }
        return toks;
    }

    private static boolean isIdentStart(char c) {
        return c == '_' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';
    }

    private static boolean isIdentPart(char c) {
        return isIdentStart(c) || c >= '0' && c <= '9';
    }

    /** The body of a string literal decoded: backtick strings are verbatim, the others take backslash escapes. */
    private static String unquote(String body, char q) {
        if (q == '`') return body;
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < body.length(); i++) {
            char c = body.charAt(i);
            if (c != '\\') {
                b.append(c);
                continue;
            }
            if (++i >= body.length()) throw failure("bad escape");
            char e = body.charAt(i);
            switch (e) {
                case '\'': case '"': case '\\': b.append(e); break;
                case '0': b.append('\0'); break;
                case 'a': b.append('\u0007'); break;
                case 'b': b.append('\b'); break;
                case 'f': b.append('\f'); break;
                case 'n': b.append('\n'); break;
                case 'r': b.append('\r'); break;
                case 't': b.append('\t'); break;
                case 'v': b.append('\u000B'); break;
                case 'x': case 'u': {
                    int n = e == 'u' ? 4 : 2;
                    if (i + 1 + n > body.length()) throw failure("bad escape");
                    int cp = hex(body.substring(i + 1, i + 1 + n));
                    i += n;
                    // A pair of escaped surrogates is one code point; a lone surrogate is U+FFFD.
                    if (cp >= 0xD800 && cp < 0xDC00 && i + 7 <= body.length() && body.charAt(i + 1) == '\\'
                            && body.charAt(i + 2) == 'u') {
                        int lo = hex(body.substring(i + 3, i + 7));
                        if (lo >= 0xDC00 && lo <= 0xDFFF) {
                            cp = Character.toCodePoint((char) cp, (char) lo);
                            i += 6;
                        }
                    }
                    if (cp >= 0xD800 && cp <= 0xDFFF) cp = 0xFFFD;
                    b.appendCodePoint(cp);
                    break;
                }
                default:
                    throw failure("bad escape \\" + e);
            }
        }
        return b.toString();
    }

    private static int hex(String digits) {
        int v = 0;
        for (int k = 0; k < digits.length(); k++) {
            int d = Character.digit(digits.charAt(k), 16);
            if (d < 0 || digits.charAt(k) > 0x7F) throw failure("bad escape");
            v = v * 16 + d;
        }
        return v;
    }

    /** Scriban's statement keywords, which this subset does not implement. */
    private static final Set<String> KEYWORDS = new HashSet<>(Arrays.asList("if", "else", "end", "for", "in", "while",
            "func", "ret", "break", "continue", "case", "when", "with", "wrap", "capture", "readonly", "import",
            "tablerow", "this", "do"));

    /** Scriban's built-in objects; a variable of the model of the same name hides one. */
    private static final Set<String> BUILTINS = new HashSet<>(Arrays.asList("array", "date", "html", "include", "math",
            "object", "regex", "string", "timespan"));

    // --- evaluator ---

    private static void evalCode(StringBuilder out, String code, JsonObject model) {
        List<Token> toks = lex(code);
        int from = 0;
        while (from < toks.size()) {
            int n = from;
            while (n < toks.size() && toks.get(n).kind != Tok.SEP) n++;
            if (n > from) out.append(renderValue(evalExpr(toks.subList(from, n), model)));
            from = n + 1;
        }
    }

    private static JsonElement nullToNull(JsonElement v) {
        return v == null || v.isJsonNull() ? null : v;
    }

    /** A primary followed by accessors; null is Scriban's null. */
    private static JsonElement evalExpr(List<Token> toks, JsonObject model) {
        JsonElement v = null;
        String name;
        Token t = toks.get(0);
        switch (t.kind) {
            case IDENT:
                name = t.text;
                if (name.equals("true") || name.equals("false")) {
                    v = new JsonPrimitive(name.equals("true"));
                } else if (name.equals("null")) {
                    v = null;
                } else if (KEYWORDS.contains(name)) {
                    throw unsupported("keyword " + name);
                } else if (model.has(name)) {
                    v = nullToNull(model.get(name));
                } else if (BUILTINS.contains(name)) {
                    throw unsupported("built-in " + name);
                }
                break;
            case LOCAL:
                name = "$" + t.text;
                break;
            case STRING:
                name = t.text;
                v = new JsonPrimitive(t.text);
                break;
            case INT:
                name = t.text;
                v = new JsonPrimitive(new BigDecimal(t.text));
                break;
            default:
                throw unsupported(t.text);
        }
        int k = 1;
        while (k < toks.size()) {
            Token a = toks.get(k);
            if (a.kind == Tok.DOT) {
                if (k + 1 >= toks.size() || toks.get(k + 1).kind != Tok.IDENT) throw unsupported("member access");
                String member = toks.get(k + 1).text;
                k += 2;
                if (v == null) throw failure("cannot get the member " + name + "." + member + " for a null object");
                name += "." + member;
                v = member(v, member);
            } else if (a.kind == Tok.LBRACK) {
                Token idx;
                boolean neg = false;
                if (k + 2 < toks.size() && (toks.get(k + 1).kind == Tok.INT || toks.get(k + 1).kind == Tok.STRING)
                        && toks.get(k + 2).kind == Tok.RBRACK) {
                    idx = toks.get(k + 1);
                    k += 3;
                } else if (k + 3 < toks.size() && toks.get(k + 1).kind == Tok.MINUS && toks.get(k + 2).kind == Tok.INT
                        && toks.get(k + 3).kind == Tok.RBRACK) {
                    idx = toks.get(k + 2);
                    neg = true;
                    k += 4;
                } else {
                    throw unsupported("indexer");
                }
                if (v == null) throw failure("object " + name + " is null, cannot access indexer");
                name += "[]";
                v = index(v, idx, neg);
            } else {
                throw unsupported(a.text);
            }
        }
        return v;
    }

    private static JsonElement member(JsonElement v, String member) {
        if (v.isJsonObject()) return nullToNull(v.getAsJsonObject().get(member));
        if (member.equals("size")) {
            if (v.isJsonArray()) return new JsonPrimitive(v.getAsJsonArray().size());
            if (v.isJsonPrimitive() && v.getAsJsonPrimitive().isString()) {
                return new JsonPrimitive(v.getAsString().length());
            }
        }
        return null;
    }

    private static JsonElement index(JsonElement v, Token idx, boolean neg) {
        if (v.isJsonObject()) {
            return idx.kind == Tok.STRING ? nullToNull(v.getAsJsonObject().get(idx.text)) : null;
        }
        if (v.isJsonArray()) {
            if (idx.kind != Tok.INT) return null;
            JsonArray a = v.getAsJsonArray();
            int n = parseIndex(idx.text);
            if (n < 0) return null;
            if (neg && n != 0) n = a.size() - n;
            return n < 0 || n >= a.size() ? null : nullToNull(a.get(n));
        }
        if (v.isJsonPrimitive() && v.getAsJsonPrimitive().isString()) {
            if (idx.kind != Tok.INT) throw unsupported("string indexer");
            String str = v.getAsString();
            int n = parseIndex(idx.text);
            if (neg && n > 0) n = str.length() - n;
            if (n < 0 || n >= str.length()) throw failure("index out of range");
            return new JsonPrimitive(String.valueOf(str.charAt(n)));
        }
        throw unsupported("indexer on a " + (v.getAsJsonPrimitive().isNumber() ? "number" : "boolean"));
    }

    /** An index as an int; -1 when it is beyond one. */
    private static int parseIndex(String digits) {
        try {
            return Integer.parseInt(digits);
        } catch (NumberFormatException e) {
            return -1;
        }
    }

    private static String renderValue(JsonElement v) {
        if (v == null || v.isJsonNull()) return "";
        if (v.isJsonPrimitive()) {
            JsonPrimitive p = v.getAsJsonPrimitive();
            if (p.isString()) return p.getAsString();
            if (p.isBoolean()) return Boolean.toString(p.getAsBoolean());
            return formatNumber(p.getAsNumber().toString());
        }
        StringBuilder b = new StringBuilder();
        writeLiteral(b, v);
        return b.toString();
    }

    /** An object or an array as Scriban writes it: {@code [1, "s", null]}, {@code {key: value, "not ident": 1}}. */
    private static void writeLiteral(StringBuilder b, JsonElement v) {
        if (v == null || v.isJsonNull()) {
            b.append("null");
        } else if (v.isJsonPrimitive()) {
            JsonPrimitive p = v.getAsJsonPrimitive();
            if (p.isString()) writeString(b, p.getAsString());
            else if (p.isBoolean()) b.append(p.getAsBoolean());
            else b.append(formatNumber(p.getAsNumber().toString()));
        } else if (v.isJsonArray()) {
            b.append('[');
            boolean first = true;
            for (JsonElement e : v.getAsJsonArray()) {
                if (!first) b.append(", ");
                first = false;
                writeLiteral(b, e);
            }
            b.append(']');
        } else {
            b.append('{');
            boolean first = true;
            for (Map.Entry<String, JsonElement> m : v.getAsJsonObject().entrySet()) {
                if (!first) b.append(", ");
                first = false;
                if (isLiteralKey(m.getKey())) b.append(m.getKey());
                else writeString(b, m.getKey());
                b.append(": ");
                writeLiteral(b, m.getValue());
            }
            b.append('}');
        }
    }

    private static boolean isLiteralKey(String k) {
        if (k.isEmpty()) return false;
        for (int i = 0; i < k.length(); ) {
            int c = k.codePointAt(i);
            if (!(c == '_' || Character.isLetter(c) || i > 0 && Character.isDigit(c))) return false;
            i += Character.charCount(c);
        }
        return true;
    }

    private static void writeString(StringBuilder b, String s) {
        b.append('"');
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            switch (c) {
                case '"': b.append("\\\""); break;
                case '\\': b.append("\\\\"); break;
                case '\u0007': b.append("\\a"); break;
                case '\b': b.append("\\b"); break;
                case '\t': b.append("\\t"); break;
                case '\n': b.append("\\n"); break;
                case '\u000B': b.append("\\v"); break;
                case '\f': b.append("\\f"); break;
                case '\r': b.append("\\r"); break;
                default:
                    if (c < 0x20) b.append(String.format("\\x%02x", (int) c));
                    else b.append(c);
            }
        }
        b.append('"');
    }

    private static final BigInteger DECIMAL_MAX_MANTISSA = BigInteger.ONE.shiftLeft(96).subtract(BigInteger.ONE);

    /**
     * A JSON number literal as Scriban renders it: an integer of 64 bits as such; anything else as .NET's decimal of
     * the literal, which keeps its scale ("1.50", "1e3" is "1000", "100e-2" is "1.00", "-0.0" is "0.0"). A literal that
     * a decimal cannot hold exactly (a mantissa beyond 2^96-1, a scale beyond 28) is not supported.
     */
    static String formatNumber(String literal) {
        try {
            return Long.toString(Long.parseLong(literal));
        } catch (NumberFormatException notLong) {
            // A decimal.
        }
        BigDecimal d;
        try {
            d = new BigDecimal(literal);
        } catch (NumberFormatException e) {
            throw unsupported("number " + literal);
        }
        if (d.scale() < -1000 || d.scale() > 1000) throw unsupported("number " + literal);
        if (d.scale() < 0) d = d.setScale(0);
        if (d.unscaledValue().abs().compareTo(DECIMAL_MAX_MANTISSA) > 0 || d.scale() > 28) {
            throw unsupported("number " + literal);
        }
        return d.toPlainString();
    }

    private static IllegalArgumentException unsupported(String what) {
        return new IllegalArgumentException("unsupported template construct: " + what);
    }

    private static IllegalArgumentException failure(String what) {
        return new IllegalArgumentException("template error: " + what);
    }
}
