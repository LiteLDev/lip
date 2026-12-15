package org.levimc.lip.catalog;

import org.levimc.lip.engine.SemVer;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;

/**
 * The loader list (lip-catalog(7), "Compatibility of the client"): the versions of LeviLamina for each game of an
 * instance, read from the {@code client} of the {@code builds} of the versions of the file of LeviLamina
 * ({@link #fromDetail}; {@link LoaderDbClient} reads it).
 */
public final class LoaderDb {
    public static final String ACTION_INSTALL = "install";
    public static final String ACTION_UPGRADE = "upgrade";
    public static final String ACTION_DOWNGRADE = "downgrade";
    public static final String ACTION_REINSTALL = "reinstall";
    public static final String ACTION_CHANGE = "change";

    private static final Pattern GAME = Pattern.compile("[vV]?[0-9]+(?:\\.[0-9]+){2,3}");
    private static final LoaderDb EMPTY = new LoaderDb(new LinkedHashMap<>(), new LinkedHashMap<>());

    /** Each game as the file writes it (without a leading "v"), to its versions in the order of the file. */
    private final Map<String, List<String>> games;
    /** Each game by its numbers ({@link #gameKey}), to the versions of the games equal to it, in the order of the file. */
    private final Map<String, List<String>> byNumbers;

    private LoaderDb(Map<String, List<String>> games, Map<String, List<String>> byNumbers) {
        this.games = Collections.unmodifiableMap(games);
        this.byNumbers = byNumbers;
    }

    public static LoaderDb empty() {
        return EMPTY;
    }

    /**
     * The loader list of the file of LeviLamina {@code d}: for each version V of it, in its order, each string of the
     * {@code client} of its {@code builds} that is a game of an instance is a game for which the list has the
     * {@code version} of V, once. Strings that are not games are left out; so is a version without a {@code version}.
     */
    public static LoaderDb fromDetail(CatalogModels.Detail d) {
        Map<String, List<String>> games = new LinkedHashMap<>();
        Map<String, List<String>> byNumbers = new LinkedHashMap<>();
        for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d == null ? null : d.versions)) {
            String version = v == null ? "" : CatalogStrings.trim(v.version);
            if (version.isEmpty() || v.builds == null) continue;
            for (String b : CatalogModels.Detail.list(v.builds.client)) {
                String key = gameKey(b);
                if (key == null) continue;
                List<String> list = games.computeIfAbsent(b, k -> new ArrayList<>());
                if (!list.contains(version)) list.add(version);
                List<String> equal = byNumbers.computeIfAbsent(key, k -> new ArrayList<>());
                if (!equal.contains(version)) equal.add(version);
            }
        }
        for (Map.Entry<String, List<String>> e : games.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        for (Map.Entry<String, List<String>> e : byNumbers.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        return new LoaderDb(games, byNumbers);
    }

    /**
     * The numbers of a game of an instance (lip-catalog(7), "Compatibility of the client"): three or four decimal
     * numbers separated by ".", optionally after a "v" or "V", written without leading zeros ("v1.21.132.01" is
     * "1.21.132.1"); null for a string that is not a game, white space included.
     */
    static String gameKey(String game) {
        if (game == null || !GAME.matcher(game).matches()) return null;
        String g = game.charAt(0) == 'v' || game.charAt(0) == 'V' ? game.substring(1) : game;
        StringBuilder out = new StringBuilder();
        for (String n : g.split("\\.", -1)) {
            if (out.length() > 0) out.append('.');
            out.append(new BigInteger(n));
        }
        return out.toString();
    }

    /** Whether a and b are games and equal: as many numbers, each equal as a number ("1.21.132.1" and "1.21.132.01"). */
    public static boolean gamesEqual(String a, String b) {
        String ka = gameKey(a);
        return ka != null && ka.equals(gameKey(b));
    }

    /** Whether s is a game of an instance (lip-catalog(7), "Compatibility of the client"). */
    public static boolean isGame(String s) {
        return gameKey(s) != null;
    }

    public Map<String, List<String>> asMap() {
        return games;
    }

    public boolean isEmpty() {
        return games.isEmpty();
    }

    public int size() {
        return games.size();
    }

    /**
     * The versions of LeviLamina of the game of an instance gameVersion: those of the games equal to it, each once, in
     * the order of the file; none when it is not a game.
     */
    public List<String> versions(String gameVersion) {
        String key = gameKey(gameVersion);
        List<String> v = key == null ? null : byNumbers.get(key);
        return v == null ? Collections.<String>emptyList() : v;
    }

    public boolean supports(String gameVersion) {
        return !versions(gameVersion).isEmpty();
    }

    public List<String> gameVersions() {
        List<String> out = new ArrayList<>(games.keySet());
        out.sort((a, b) -> {
            int c = CatalogModels.Versions.compareVersions(CatalogModels.Versions.normalizeSemverInput(a),
                    CatalogModels.Versions.normalizeSemverInput(b));
            return c != 0 ? -c : -a.compareTo(b);
        });
        return out;
    }

    public String resolveGame(String spec) {
        spec = CatalogModels.Versions.normalizeSemverInput(spec);
        List<String> list = gameVersions();
        if (spec.equalsIgnoreCase("latest")) {
            return list.isEmpty() ? null : list.get(0);
        }
        if (games.containsKey(spec)) {
            return spec;
        }
        for (String g : list) {
            if (gamesEqual(g, spec) || versionEqual(g, spec)) {
                return g;
            }
        }
        for (String g : list) {
            if (hasVersionPrefix(g, spec)) {
                return g;
            }
        }
        return null;
    }

    private static String[] segments(String v) {
        return CatalogStrings.trim(v).split("\\.", -1);
    }

    private static boolean segmentEqual(String a, String b) {
        Long na = atoi(a);
        Long nb = atoi(b);
        if (na != null && nb != null) {
            return na.longValue() == nb.longValue();
        }
        return a.equalsIgnoreCase(b);
    }

    private static Long atoi(String s) {
        if (s.isEmpty()) {
            return null;
        }
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            boolean sign = i == 0 && (c == '+' || c == '-') && s.length() > 1;
            if (!sign && (c < '0' || c > '9')) {
                return null;
            }
        }
        try {
            return Long.parseLong(s);
        } catch (NumberFormatException e) {
            return null;
        }
    }

    public static boolean versionEqual(String a, String b) {
        String[] sa = segments(a);
        String[] sb = segments(b);
        if (sa.length != sb.length) {
            return false;
        }
        for (int i = 0; i < sa.length; i++) {
            if (!segmentEqual(sa[i], sb[i])) {
                return false;
            }
        }
        return true;
    }

    public static boolean hasVersionPrefix(String version, String prefix) {
        String[] sv = segments(version);
        String[] sp = segments(prefix);
        if (CatalogStrings.trim(prefix).isEmpty() || sp.length > sv.length) {
            return false;
        }
        for (int i = 0; i < sp.length; i++) {
            if (!segmentEqual(sv[i], sp[i])) {
                return false;
            }
        }
        return true;
    }

    public static String loaderLatest(List<String> list) {
        return list == null || list.isEmpty() ? "" : list.get(0);
    }

    public static String loaderLatestStable(List<String> list) {
        if (list != null) {
            for (String v : list) {
                if (!CatalogModels.Versions.isPrerelease(v)) {
                    return v;
                }
            }
        }
        return "";
    }

    public static String findLoaderVersion(List<String> list, String want) {
        String w = CatalogModels.Versions.normalizeSemverInput(want);
        if (w.isEmpty() || list == null) {
            return null;
        }
        for (String v : list) {
            String t = CatalogStrings.trim(v);
            if (t.equalsIgnoreCase(w) || CatalogModels.Versions.normalizeSemverInput(t).equalsIgnoreCase(w)) {
                return t;
            }
        }
        return null;
    }

    public static int compareLoaderVersions(String a, String b) {
        return CatalogModels.Versions.compare(a, b);
    }

    public static String loaderAction(String current, String target) {
        if (CatalogStrings.trim(current).isEmpty()) {
            return ACTION_INSTALL;
        }
        SemVer sc = CatalogModels.Versions.parseSemver(current);
        SemVer st = CatalogModels.Versions.parseSemver(target);
        if (sc == null || st == null) {
            if (CatalogModels.Versions.normalizeSemverInput(current).equalsIgnoreCase(CatalogModels.Versions.normalizeSemverInput(target))) {
                return ACTION_REINSTALL;
            }
            return ACTION_CHANGE;
        }
        int c = st.compareTo(sc);
        if (c > 0) {
            return ACTION_UPGRADE;
        }
        if (c < 0) {
            return ACTION_DOWNGRADE;
        }
        return ACTION_REINSTALL;
    }

    @Override
    public boolean equals(Object o) {
        return o instanceof LoaderDb && ((LoaderDb) o).games.equals(games);
    }

    @Override
    public int hashCode() {
        return games.hashCode();
    }

    // #region Choosing a version

    /** The versions of the game version mcVersion in db: its exact key, else the key equal segment by segment; null when none. */
    public static List<String> resolveSupportedVersions(Map<String, List<String>> db, String mcVersion) {
        String v = mcVersion == null ? "" : mcVersion.trim();
        if (v.isEmpty() || db == null) {
            return null;
        }
        List<String> exact = db.get(v);
        if (exact != null && !exact.isEmpty()) {
            return exact;
        }
        for (Map.Entry<String, List<String>> e : db.entrySet()) {
            if (LoaderDb.versionEqual(e.getKey(), v) && e.getValue() != null && !e.getValue().isEmpty()) {
                return e.getValue();
            }
        }
        return null;
    }

    /** The newest version (pre-releases included); "" for none. */
    public static String pickPreferredVersion(List<String> versions) {
        List<String> sorted = sortVersions(versions);
        return sorted.isEmpty() ? "" : sorted.get(0);
    }

    /** Trimmed, de-duplicated, newest first (stable). */
    public static List<String> sortVersions(List<String> versions) {
        List<String> out = new ArrayList<>();
        if (versions != null) {
            for (String v : versions) {
                String t = v == null ? "" : v.trim();
                if (!t.isEmpty() && !out.contains(t)) out.add(t);
            }
        }
        out.sort((x, y) -> -CatalogModels.Versions.compare(x, y));
        return out;
    }

    /** requested in supported (case-insensitive); null when absent. */
    public static String findRequestedVersion(String requested, List<String> supported) {
        String want = requested == null ? "" : requested.trim();
        if (want.isEmpty() || supported == null) return null;
        for (String v : supported) if (v.trim().equalsIgnoreCase(want)) return v.trim();
        return null;
    }

    // #endregion
}
