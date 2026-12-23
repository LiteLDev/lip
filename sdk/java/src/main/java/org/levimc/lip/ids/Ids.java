package org.levimc.lip.ids;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.util.List;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.LegacyVariantsCore;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;

/** Operations of the module {@code ids} (protocol/lip-sdk.3.scd, "ids"). */
public final class Ids {
    private static final String SCHEME = "levimc";
    private static final String PREFIX = SCHEME + "://";
    private static final String SIDE_CLIENT = "client";
    private static final String SIDE_SERVER = "server";
    private static final int MAX_LINK_LENGTH = 2048;
    private static final char[] HEX = "0123456789ABCDEF".toCharArray();

    private Ids() {
    }

    public static boolean isValidId(String id) {
        return id != null && SourceChecks.checkModulePath(id) == null;
    }

    public static boolean isValidVariant(String variant) {
        return SourceChecks.isValidVariant(variant);
    }

    public static String packageKey(String id) {
        return SourceChecks.asciiLower(id);
    }

    public static String identity(String id, String variant) {
        String base = id == null ? "" : id;
        return variant == null || variant.isEmpty() ? base : base + "#" + variant;
    }

    public static String displayId(String id) {
        return LegacyVariantsCore.displayId(id);
    }

    public static PackageSpec parseSpec(String spec) {
        if (spec == null || spec.isEmpty()) return null;
        int at = spec.indexOf('@');
        String version = at < 0 ? null : spec.substring(at + 1);
        if (at >= 0 && version.isEmpty()) return null;
        String head = at < 0 ? spec : spec.substring(0, at);
        String expanded = SourceChecks.expandShort(head);
        int hash = expanded.indexOf('#');
        String id = hash < 0 ? expanded : expanded.substring(0, hash);
        String variant = hash < 0 ? "" : expanded.substring(hash + 1);
        if (hash >= 0 && variant.isEmpty()) return null;
        if (!isValidId(id)) return null;
        if (!variant.isEmpty() && !SourceChecks.isVariant(variant)) return null;
        return new PackageSpec(id, variant, version);
    }

    public static DependencyKey classifyDependency(String key, String value) throws LipException {
        if (key == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "no key");
        }
        if (key.startsWith("@")) {
            boolean isFake = SourceChecks.MODPACK_KEY.equals(key) || SourceChecks.LIBRARY_KEY.equals(key);
            if (isFake && !SourceChecks.MODPACK_VALUE.equals(value)) {
                throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                        "the value of '" + key + "' must be \"" + SourceChecks.MODPACK_VALUE + "\", not '" + value + "'");
            }
            return new DependencyKey(key, isFake ? "fake" : "ignored", false, key, null, null, null, null);
        }
        String expanded = SourceChecks.expandShort(key);
        boolean isShort = !expanded.equals(key);
        int hash = expanded.indexOf('#');
        String id = hash < 0 ? expanded : expanded.substring(0, hash);
        String variant = hash < 0 ? "" : expanded.substring(hash + 1);
        if (hash >= 0 && variant.isEmpty()) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "'" + key + "' names an empty variant: the default one is written without '#'");
        }
        if (SourceChecks.asciiEqualsIgnoreCase(id, SourceChecks.BDS)
                || SourceChecks.asciiEqualsIgnoreCase(id, SourceChecks.MINECRAFT)) {
            if (!variant.isEmpty() && !SourceChecks.BUILD_WINDOWS.equals(variant)
                    && !SourceChecks.BUILD_LINUX.equals(variant)) {
                throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                        "'" + key + "': the game takes the variant \"\", \"" + SourceChecks.BUILD_WINDOWS
                                + "\" or \"" + SourceChecks.BUILD_LINUX + "\", not '" + variant + "'");
            }
            String canonical = variant.isEmpty() ? SourceChecks.MINECRAFT : SourceChecks.MINECRAFT + "#" + variant;
            return new DependencyKey(key, "virtual", isShort, expanded, SourceChecks.MINECRAFT, null, variant, canonical);
        }
        String reason = SourceChecks.checkModulePath(id);
        if (reason != null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "'" + key + "' is not a dependency key: " + reason);
        }
        return new DependencyKey(key, "normal", isShort, expanded, id, variant, null, null);
    }

    public static DeepLink parseLink(String link) throws LipException {
        if (link == null) throw invalidLink("no link");
        if (link.length() > MAX_LINK_LENGTH) {
            throw invalidLink("it is longer than " + MAX_LINK_LENGTH + " characters");
        }
        for (int i = 0; i < link.length(); i++) {
            char c = link.charAt(i);
            if (c == '%') {
                if (i + 2 >= link.length() || hex(link.charAt(i + 1)) < 0 || hex(link.charAt(i + 2)) < 0) {
                    throw invalidLink("a '%' does not start a percent-encoded octet");
                }
            } else if (!uriChar(c)) {
                throw invalidLink("it has the character '" + c + "', which a URI cannot have");
            }
        }
        if (!isLink(link)) throw invalidLink("it does not start with " + PREFIX);
        String rest = link.substring(PREFIX.length());
        int hash = rest.indexOf('#');
        if (hash >= 0) rest = rest.substring(0, hash);
        int q = rest.indexOf('?');
        String query = q < 0 ? "" : rest.substring(q + 1);
        String head = q < 0 ? rest : rest.substring(0, q);
        int slash = head.indexOf('/');
        String action = slash < 0 ? head : head.substring(0, slash);
        if (!action.equalsIgnoreCase("install")) {
            throw invalidLink("its action \"" + action + "\" is not install");
        }
        String raw = slash < 0 ? "" : head.substring(slash + 1);
        if (raw.endsWith("/")) raw = raw.substring(0, raw.length() - 1);
        if (raw.isEmpty()) throw invalidLink("it names no package");
        String path = decode(raw);
        String reason = SourceChecks.checkModulePath(path);
        if (reason != null) throw invalidLink("'" + path + "' is not a valid module path: " + reason);
        String version = null, variant = null, side = null;
        for (String param : query.split("&", -1)) {
            if (param.isEmpty()) continue;
            int eq = param.indexOf('=');
            String name = decode(eq < 0 ? param : param.substring(0, eq));
            String value = eq < 0 ? "" : decode(param.substring(eq + 1));
            switch (name) {
                case "version":
                    if (version != null) throw invalidLink("it has version more than once");
                    if (!value.isEmpty() && SemVerCore.parse(value) == null) {
                        throw invalidLink("its version \"" + value + "\" is not a SemVer version");
                    }
                    version = value;
                    break;
                case "variant":
                    if (variant != null) throw invalidLink("it has variant more than once");
                    if (!value.isEmpty() && !SourceChecks.isVariant(value)) {
                        throw invalidLink("its variant \"" + value + "\" is not valid");
                    }
                    variant = value;
                    break;
                case "side":
                    if (side != null) throw invalidLink("it has side more than once");
                    if (!value.equals(SIDE_SERVER) && !value.equals(SIDE_CLIENT)) {
                        throw invalidLink("its side \"" + value + "\" is not server or client");
                    }
                    side = value;
                    break;
                default:
                    break;
            }
        }
        return new DeepLink("install", path, version == null ? "" : version,
                variant == null ? "" : variant, side == null ? "" : side);
    }

    public static String formatLink(DeepLink link) throws LipException {
        if (link == null) throw invalidLink("no link");
        if (!link.action().isEmpty() && !"install".equalsIgnoreCase(link.action())) {
            throw invalidLink("its action is not install");
        }
        StringBuilder b = new StringBuilder(PREFIX).append("install/");
        encode(b, link.modulePath(), true);
        char sep = '?';
        String[][] params = {{"variant", link.variant()}, {"version", link.version()}, {"side", link.side()}};
        for (String[] p : params) {
            if (p[1] == null || p[1].isEmpty()) continue;
            b.append(sep).append(p[0]).append('=');
            encode(b, p[1], false);
            sep = '&';
        }
        String uri = b.toString();
        DeepLink parsed = parseLink(uri);
        if (!parsed.modulePath().equals(link.modulePath()) || !parsed.variant().equals(link.variant())
                || !parsed.version().equals(link.version()) || !parsed.side().equals(link.side())) {
            throw invalidLink("the link does not preserve its fields");
        }
        return uri;
    }

    public static boolean isLink(String argument) {
        return argument != null && argument.regionMatches(true, 0, PREFIX, 0, PREFIX.length());
    }

    public static String linkFromArgs(List<String> arguments) {
        if (arguments == null) return null;
        for (int i = 0; i < arguments.size(); i++) {
            String a = arguments.get(i);
            if (a == null || !isUriFlag(a)) continue;
            if (a.length() > 5) return a.substring(6);
            return i + 1 < arguments.size() ? arguments.get(i + 1) : null;
        }
        for (String a : arguments) if (isLink(a)) return a;
        return null;
    }

    private static boolean isUriFlag(String arg) {
        return arg.equalsIgnoreCase("--uri") || arg.regionMatches(true, 0, "--uri=", 0, 6);
    }

    private static LipException invalidLink(String reason) {
        return new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, reason);
    }

    private static void encode(StringBuilder b, String s, boolean keepSlash) {
        for (byte x : s.getBytes(StandardCharsets.UTF_8)) {
            int c = x & 0xff;
            if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9'
                    || c == '-' || c == '.' || c == '_' || c == '~' || keepSlash && c == '/') {
                b.append((char) c);
            } else {
                b.append('%').append(HEX[c >> 4]).append(HEX[c & 15]);
            }
        }
    }

    private static String decode(String s) throws LipException {
        if (s.indexOf('%') < 0) return s;
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c == '%') {
                out.write(hex(s.charAt(i + 1)) * 16 + hex(s.charAt(i + 2)));
                i += 2;
            } else {
                out.write(c);
            }
        }
        try {
            return StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT)
                    .decode(ByteBuffer.wrap(out.toByteArray())).toString();
        } catch (CharacterCodingException e) {
            throw invalidLink("its percent-encoded octets are not UTF-8");
        }
    }

    private static int hex(char c) {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }

    private static boolean uriChar(char c) {
        return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9'
                || "-._~:/?#[]@!$&'()*+,;=".indexOf(c) >= 0;
    }
}
