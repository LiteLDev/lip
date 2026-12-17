package org.levimc.lip.internal;

import java.io.File;
import java.math.BigInteger;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Pattern;

/**
 * Shared pure-Java validation, string, dependency-kind and game-version helpers used across SDK packages.
 */
public final class SourceChecks {
    public static final String LITELDEV_PREFIX = "github.com/LiteLDev/";
    public static final String MINECRAFT = "github.com/LiteLDev/minecraft";
    public static final String BDS = "github.com/LiteLDev/bds";
    public static final String LEVILAMINA = "github.com/LiteLDev/LeviLamina";
    public static final String MODPACK_KEY = "@modpack";
    public static final String MODPACK_VALUE = "*";
    public static final String LIBRARY_KEY = "@library";
    public static final String BUILD_WINDOWS = "windows";
    public static final String BUILD_LINUX = "linux";
    public static final String INTERNAL_PREFIX = "levimc.internal/";

    public static final List<String> IMPLICIT_LIBRARY = Collections.unmodifiableList(Arrays.asList(
            "github.com/LiteLDev/LeviLamina",
            "github.com/LiteLDev/CrashLogger",
            "github.com/LiteLDev/bedrock-runtime-data",
            "github.com/LiteLDev/PeEditor",
            "github.com/LiteLDev/PreLoader"));

    private static final Pattern VARIANT = Pattern.compile("[a-z0-9_]+(/[a-z0-9_]+)?");

    private SourceChecks() {
    }

    public static String trim(String s) {
        return s == null ? "" : s.trim();
    }

    public static String key(String id) {
        return id == null ? "" : id.trim().toLowerCase(Locale.ROOT);
    }

    public static String asciiLower(String s) {
        if (s == null) return "";
        char[] c = s.toCharArray();
        for (int i = 0; i < c.length; i++) if (c[i] >= 'A' && c[i] <= 'Z') c[i] = (char) (c[i] + ('a' - 'A'));
        return new String(c);
    }

    public static boolean asciiEqualsIgnoreCase(String a, String b) {
        if (a == null || b == null || a.length() != b.length()) return false;
        for (int i = 0; i < a.length(); i++) {
            char x = a.charAt(i), y = b.charAt(i);
            if (x >= 'A' && x <= 'Z') x += 32;
            if (y >= 'A' && y <= 'Z') y += 32;
            if (x != y) return false;
        }
        return true;
    }

    public static boolean isVariant(String s) {
        return s != null && VARIANT.matcher(s).matches();
    }

    public static boolean isValidVariant(String s) {
        return s != null && (s.isEmpty() || VARIANT.matcher(s).matches());
    }

    public static String checkModulePath(String path) {
        if (path == null) return "no package id";
        if (path.isEmpty()) return "empty string";
        if (path.startsWith("-")) return "leading dash";
        if (path.contains("//")) return "double slash";
        if (path.endsWith("/")) return "trailing slash";
        int slash = path.indexOf('/');
        String first = slash < 0 ? path : path.substring(0, slash);
        if (first.isEmpty()) return "leading slash";
        if (!first.contains(".")) return "missing dot in first path element";
        for (int i = 0; i < first.length(); i++) {
            char c = first.charAt(i);
            if (!(c == '-' || c == '.' || c >= '0' && c <= '9' || c >= 'a' && c <= 'z')) {
                return "invalid char '" + c + "' in first path element";
            }
        }
        for (String elem : path.split("/")) {
            String reason = checkElement(elem);
            if (reason != null) return reason;
        }
        return majorVersionOk(path) ? null : "invalid version suffix";
    }

    private static String checkElement(String elem) {
        if (elem.startsWith(".")) return "leading dot in path element";
        if (elem.endsWith(".")) return "trailing dot in path element";
        for (int i = 0; i < elem.length(); i++) {
            char c = elem.charAt(i);
            if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || "-._~".indexOf(c) >= 0)) {
                return "invalid char '" + c + "'";
            }
        }
        int dot = elem.indexOf('.');
        String shortName = (dot < 0 ? elem : elem.substring(0, dot)).toUpperCase(Locale.ROOT);
        if (shortName.matches("CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]")) return "'" + elem + "' disallowed as path element";
        return shortName.matches(".*~[0-9]+") ? "trailing tilde and digits in path element" : null;
    }

    private static boolean majorVersionOk(String path) {
        if (path.startsWith("gopkg.in/")) {
            return path.matches("gopkg\\.in/.+\\.v(0|[1-9][0-9]*)(-unstable)?");
        }
        int i = path.length();
        boolean dot = false;
        while (i > 0 && (path.charAt(i - 1) >= '0' && path.charAt(i - 1) <= '9' || path.charAt(i - 1) == '.')) {
            dot |= path.charAt(i - 1) == '.';
            i--;
        }
        if (i <= 1 || i == path.length() || path.charAt(i - 1) != 'v' || path.charAt(i - 2) != '/') return true;
        String major = path.substring(i - 2);
        return !dot && major.length() > 2 && major.charAt(2) != '0' && !major.equals("/v1");
    }

    public static String expandShort(String key) {
        if (key == null || key.isEmpty() || key.startsWith("@")) return key;
        int end = key.indexOf('@');
        String location = end < 0 ? key : key.substring(0, end);
        int hash = location.indexOf('#');
        if (hash >= 0) location = location.substring(0, hash);
        return location.isEmpty() || location.indexOf('/') >= 0 ? key : LITELDEV_PREFIX + key;
    }

    public static boolean isGame(String id) {
        return asciiEqualsIgnoreCase(id, MINECRAFT) || asciiEqualsIgnoreCase(id, BDS);
    }

    public static boolean isBds(String key) {
        if (key == null) return false;
        String k = key.trim();
        int hash = k.indexOf('#');
        return asciiEqualsIgnoreCase(hash < 0 ? k : k.substring(0, hash), BDS);
    }

    public static boolean isClientGame(String location) {
        return location != null && asciiEqualsIgnoreCase(location.trim(), MINECRAFT);
    }

    public static boolean isGameDependencyKey(String key) {
        if (key == null) return false;
        String k = key.trim();
        int hash = k.indexOf('#');
        String loc = hash < 0 ? k : k.substring(0, hash);
        return isGame(loc);
    }

    public static boolean isClientGameDependency(String key) {
        return key != null && key.indexOf('#') < 0 && isGameDependencyKey(key);
    }

    public static boolean isGameVariant(String variant) {
        return variant != null && (variant.isEmpty() || variant.equals(BUILD_WINDOWS) || variant.equals(BUILD_LINUX));
    }

    public static String canonicalGameDependency(String key) {
        if (!isGameDependencyKey(key)) return null;
        int hash = key.indexOf('#');
        return MINECRAFT + (hash < 0 ? "" : key.substring(hash));
    }

    public static boolean isLiteLDev(String id) {
        return id != null && id.regionMatches(true, 0, LITELDEV_PREFIX, 0, LITELDEV_PREFIX.length())
                && id.length() > LITELDEV_PREFIX.length();
    }

    public static boolean declaresLibrary(String id, Map<String, String> deps) {
        if (deps != null && MODPACK_VALUE.equals(deps.get(LIBRARY_KEY))) return true;
        if (id == null) return false;
        int hash = id.indexOf('#');
        String bare = hash < 0 ? id : id.substring(0, hash);
        for (String known : IMPLICIT_LIBRARY) if (asciiEqualsIgnoreCase(bare, known)) return true;
        return false;
    }

    public static List<String> clientGameVersions(String game) {
        String g = game == null ? "" : game.trim();
        if (!g.isEmpty() && (g.charAt(0) == 'v' || g.charAt(0) == 'V')) g = g.substring(1);
        String[] parts = g.split("\\.", -1);
        if (parts.length != 3 && parts.length != 4) return Collections.emptyList();
        BigInteger[] n = new BigInteger[parts.length];
        for (int i = 0; i < parts.length; i++) {
            if (!digits(parts[i])) return Collections.emptyList();
            n[i] = new BigInteger(parts[i]);
        }
        BigInteger c = n[2], d = n.length == 4 ? n[3] : null;
        BigInteger hundred = BigInteger.valueOf(100);
        if (c.compareTo(BigInteger.valueOf(1000)) >= 0) {
            d = c.mod(hundred);
            c = c.divide(hundred);
        }
        List<String> out = new ArrayList<>();
        String release = n[0] + "." + n[1] + "." + c;
        out.add(release);
        if (d != null) out.add(release + "-patch." + d);
        return out;
    }

    public static boolean clientGameSatisfies(String game, String range) {
        SemVerCore.Range r = range == null ? null : SemVerCore.Range.parse(range.trim());
        if (r == null) return false;
        List<String> v = clientGameVersions(game);
        if (v.isEmpty()) return false;
        if (r.matches(v.get(0))) return true;
        return v.size() > 1 && range.contains("-patch") && r.matches(v.get(1));
    }

    private static boolean digits(String s) {
        if (s.isEmpty()) return false;
        for (int i = 0; i < s.length(); i++) {
            if (s.charAt(i) < '0' || s.charAt(i) > '9') return false;
        }
        return true;
    }

    public static boolean deleteRecursively(File f) {
        if (f == null || !f.exists()) return true;
        if (f.isDirectory() && !Files.isSymbolicLink(f.toPath())) {
            File[] children = f.listFiles();
            if (children != null) {
                for (File c : children) deleteRecursively(c);
            }
        }
        return f.delete();
    }

    public static List<String> walkFiles(File root) {
        List<String> out = new ArrayList<>();
        walkFiles(root, "", out);
        Collections.sort(out);
        return out;
    }

    private static void walkFiles(File dir, String prefix, List<String> out) {
        String[] names = dir.list();
        if (names == null) return;
        for (String n : names) {
            File f = new File(dir, n);
            if (Files.isSymbolicLink(f.toPath())) continue;
            String rel = prefix.isEmpty() ? n : prefix + "/" + n;
            if (f.isDirectory()) walkFiles(f, rel, out);
            else if (f.isFile()) out.add(rel);
        }
    }

    public static String tomlString(String s) {
        StringBuilder b = new StringBuilder("\"");
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c == '\\') b.append("\\\\");
            else if (c == '"') b.append("\\\"");
            else if (c == '\n') b.append("\\n");
            else if (c == '\r') b.append("\\r");
            else if (c == '\t') b.append("\\t");
            else if (c < 0x20 || c == 0x7f) b.append(String.format("\\u%04x", (int) c));
            else b.append(c);
        }
        return b.append('"').toString();
    }

    public static String tomlTemplateString(String s) {
        String t = s.replace("{{", "{{\"{{\"}}");
        StringBuilder b = new StringBuilder("\"");
        for (int i = 0; i < t.length(); i++) {
            char c = t.charAt(i);
            if (c == '"' || c == '\\') b.append('\\').append(c);
            else if (c < 0x20 || c == 0x7f) b.append(String.format(Locale.ROOT, "\\u%04X", (int) c));
            else b.append(c);
        }
        return b.append('"').toString();
    }
}
