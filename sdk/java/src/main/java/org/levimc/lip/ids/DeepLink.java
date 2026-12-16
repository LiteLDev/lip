package org.levimc.lip.ids;

import org.levimc.lip.engine.SemVer;
import org.levimc.lip.engine.Source;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;

/**
 * A link that asks to install a package (lip-uri(7), "Reading a link"):
 * {@code levimc://install/<module path>?variant=<v>&version=<semver>&side=<client|server>}, its parameters in any
 * order.
 * A link without {@code side} names the side of the program that reads it: {@link #SIDE_CLIENT}, as the SDK reads
 * links for the launchers ({@link #namesSide} tells whether the link named it).
 */
public final class DeepLink {
    public static final String SCHEME = "levimc";
    public static final String SIDE_CLIENT = "client", SIDE_SERVER = "server";
    static final int MAX_LENGTH = 2048;
    private static final String PREFIX = SCHEME + "://";

    final String modulePath;
    /** The module path, its case kept. */
    public String modulePath() {
        return modulePath;
    }
    final String version;
    /** The version, or "" when the link names none. */
    public String version() {
        return version;
    }
    final String variant;
    /** The variant, or "" for the default variant. */
    public String variant() {
        return variant;
    }
    final String side;
    /** {@link #SIDE_CLIENT} or {@link #SIDE_SERVER}. */
    public String side() {
        return side;
    }
    final boolean namesSide;
    /** Whether the link names its side; when it does not, {@link #side} is {@link #SIDE_CLIENT}. */
    public boolean namesSide() {
        return namesSide;
    }

    private DeepLink(String modulePath, String version, String variant, String side, boolean namesSide) {
        this.modulePath = modulePath;
        this.version = version;
        this.variant = variant;
        this.side = side;
        this.namesSide = namesSide;
    }

    /** Thrown for an invalid link, with the reason. */
    public static final class InvalidException extends Exception {
        InvalidException(String reason) {
            super(reason);
        }
    }

    /** Whether {@code uri} is of the scheme {@code levimc} (ASCII case-insensitively), valid or not. */
    public static boolean isLink(String uri) {
        return uri != null && uri.regionMatches(true, 0, PREFIX, 0, PREFIX.length());
    }

    /** Whether arg is the option {@code --uri} or {@code --uri=<link>}, its name compared ASCII case-insensitively. */
    private static boolean isUriFlag(String arg) {
        return arg != null && (arg.equalsIgnoreCase("--uri") || arg.regionMatches(true, 0, "--uri=", 0, 6));
    }

    /**
     * The link of a command line: the argument after {@code --uri}, the value of {@code --uri=<link>}, or else the
     * first argument that is a link ({@link #isLink}), as Windows passes it ("%1"); null when there is none. The link
     * is returned as it is given, so that {@link #parse} rejects one with white space around it.
     */
    public static String linkFromArgs(java.util.List<String> args) {
        if (args == null) return null;
        for (int i = 0; i < args.size(); i++) {
            String a = args.get(i);
            if (a == null || !isUriFlag(a)) continue;
            if (a.length() > 5) return a.substring(6);
            return i + 1 < args.size() ? args.get(i + 1) : null;
        }
        for (String a : args) if (isLink(a)) return a;
        return null;
    }

    /** Reads a link; an invalid one throws with the reason. */
    public static DeepLink parse(String link) throws InvalidException {
        if (link == null) throw new InvalidException("no link");
        if (link.length() > MAX_LENGTH) throw new InvalidException("it is longer than " + MAX_LENGTH + " characters");
        for (int i = 0; i < link.length(); i++) {
            char c = link.charAt(i);
            if (c == '%') {
                if (i + 2 >= link.length() || hex(link.charAt(i + 1)) < 0 || hex(link.charAt(i + 2)) < 0) {
                    throw new InvalidException("a '%' does not start a percent-encoded octet");
                }
            } else if (!uriChar(c)) {
                throw new InvalidException("it has the character '" + c + "', which a URI cannot have");
            }
        }
        if (!isLink(link)) throw new InvalidException("it does not start with " + PREFIX);
        String rest = link.substring(PREFIX.length());
        int hash = rest.indexOf('#');
        if (hash >= 0) rest = rest.substring(0, hash);
        int q = rest.indexOf('?');
        String query = q < 0 ? "" : rest.substring(q + 1);
        String head = q < 0 ? rest : rest.substring(0, q);
        int slash = head.indexOf('/');
        String action = slash < 0 ? head : head.substring(0, slash);
        if (!action.equalsIgnoreCase("install")) throw new InvalidException("its action \"" + action + "\" is not install");
        String raw = slash < 0 ? "" : head.substring(slash + 1);
        if (raw.endsWith("/")) raw = raw.substring(0, raw.length() - 1);
        if (raw.isEmpty()) throw new InvalidException("it names no package");
        String path = decode(raw);
        String reason = Source.checkModulePath(path);
        if (reason != null) throw new InvalidException("'" + path + "' is not a valid module path: " + reason);
        String version = null, variant = null, side = null;
        for (String param : query.split("&", -1)) {
            if (param.isEmpty()) continue;
            int eq = param.indexOf('=');
            String name = decode(eq < 0 ? param : param.substring(0, eq));
            String value = eq < 0 ? "" : decode(param.substring(eq + 1));
            switch (name) {
                case "version":
                    if (version != null) throw new InvalidException("it has version more than once");
                    if (!value.isEmpty() && SemVer.parse(value) == null) {
                        throw new InvalidException("its version \"" + value + "\" is not a SemVer version");
                    }
                    version = value;
                    break;
                case "variant":
                    if (variant != null) throw new InvalidException("it has variant more than once");
                    if (!value.isEmpty() && !Source.isVariant(value)) throw new InvalidException("its variant \"" + value + "\" is not valid");
                    variant = value;
                    break;
                case "side":
                    if (side != null) throw new InvalidException("it has side more than once");
                    if (!value.equals(SIDE_SERVER) && !value.equals(SIDE_CLIENT)) {
                        throw new InvalidException("its side \"" + value + "\" is not server or client");
                    }
                    side = value;
                    break;
                default:
                    break; // other parameters are not read
            }
        }
        return new DeepLink(path, version == null ? "" : version, variant == null ? "" : variant,
                side == null ? SIDE_CLIENT : side, side != null);
    }

    /** The package argument of the link: the module path, '#' and the variant unless default, '@' and the version. */
    public String packageArgument() {
        return modulePath + (variant.isEmpty() ? "" : "#" + variant) + (version.isEmpty() ? "" : "@" + version);
    }

    public boolean isServer() {
        return SIDE_SERVER.equals(side);
    }

    /**
     * Writes a link in its canonical form (lip-uri(7), "Writing a link"):
     * {@code levimc://install/<module path>}, then the parameters {@code variant}, {@code version} and {@code side},
     * in this order, each only when given. Every octet of the UTF-8 of a value other than A-Z, a-z, 0-9, '-', '.',
     * '_' and '~' is percent-encoded with uppercase hex digits; the module path is written as it is, but for such
     * octets other than '/'.
     *
     * @param version null or "" for none
     * @param variant null or "" for the default variant
     * @param side    null for none, else {@link #SIDE_CLIENT} or {@link #SIDE_SERVER}
     */
    public static String format(String modulePath, String version, String variant, String side) {
        if (modulePath == null || modulePath.isEmpty()) throw new IllegalArgumentException("no module path");
        StringBuilder b = new StringBuilder(PREFIX).append("install/");
        encode(b, modulePath, true);
        char sep = '?';
        String[][] params = {{"variant", variant}, {"version", version}, {"side", side}};
        for (String[] p : params) {
            if (p[1] == null || p[1].isEmpty()) continue;
            b.append(sep).append(p[0]).append('=');
            encode(b, p[1], false);
            sep = '&';
        }
        return b.toString();
    }

    /** This link in its canonical form ({@link #format}): what it names, its side only when it names one. */
    public String format() {
        return format(modulePath, version, variant, namesSide ? side : null);
    }

    private static void encode(StringBuilder b, String s, boolean keepSlash) {
        for (byte x : s.getBytes(StandardCharsets.UTF_8)) {
            int c = x & 0xff;
            if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_'
                    || c == '~' || keepSlash && c == '/') {
                b.append((char) c);
            } else {
                b.append('%').append(HEX[c >> 4]).append(HEX[c & 15]);
            }
        }
    }

    private static final char[] HEX = "0123456789ABCDEF".toCharArray();

    @Override
    public String toString() {
        return "DeepLink{" + packageArgument() + ", side=" + side + "}";
    }

    /** Percent-decodes {@code s} (validated already), reading the octets as UTF-8, which they must be. */
    private static String decode(String s) throws InvalidException {
        if (s.indexOf('%') < 0) return s;
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c == '%') {
                out.write(hex(s.charAt(i + 1)) * 16 + hex(s.charAt(i + 2)));
                i += 2;
            } else {
                out.write(c); // a URI character is ASCII
            }
        }
        try {
            return StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(out.toByteArray())).toString();
        } catch (CharacterCodingException e) {
            throw new InvalidException("its percent-encoded octets are not UTF-8");
        }
    }

    private static int hex(char c) {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }

    /** RFC 3986's unreserved and reserved characters ('%' is checked apart). */
    private static boolean uriChar(char c) {
        return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9'
                || "-._~:/?#[]@!$&'()*+,;=".indexOf(c) >= 0;
    }
}
