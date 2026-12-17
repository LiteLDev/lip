package org.levimc.lip.curseforge;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import org.levimc.lip.host.Host;

/** Operations of the module {@code curseforge} (prot/lip-sdk.3.scd, "curseforge"; prot/lip-package.7.scd). */
public final class CurseForge {
    private static final long RELEASE_WINDOW_SECONDS = 30 * 60;
    private static final Pattern WORD = Pattern.compile("[a-z0-9]+");
    private static final Pattern VERSION_WORD = Pattern.compile("v?[0-9]+");
    private static final Map<String, Integer> SIDE_WORDS = new HashMap<>();

    static {
        for (String w : new String[] {"b", "bp", "beh", "behavior", "behaviour", "behaviors", "behaviours"}) {
            SIDE_WORDS.put(w, 1);
        }
        for (String w : new String[] {"r", "rp", "res", "resource", "resources"}) {
            SIDE_WORDS.put(w, 2);
        }
    }

    private CurseForge() {
    }

    public static CurseForgeClient open(String apiKey, Host host) {
        if (host == null) throw new NullPointerException("host");
        return new CurseForgeClient(apiKey, host);
    }

    public static String fileVersion(long fileId, int releaseType) {
        String v = fileId + ".0.0";
        if (releaseType == 1) return v;
        return v + (releaseType == 2 ? "-beta" : "-alpha");
    }

    public static Map<Long, List<Long>> fileGroups(List<CurseForgeFile> files) {
        if (files == null || files.isEmpty()) return Collections.emptyMap();
        Map<String, List<Object[]>> byKey = new LinkedHashMap<>();
        for (CurseForgeFile f : files) {
            if (f == null || f.fileDate() == null) continue;
            Object[] key = releaseKey(f.fileName());
            if (key == null) continue;
            String full = key[0] + "\0" + String.join(",", new TreeSet<>(f.gameVersions())) + "\0" + f.releaseType();
            byKey.computeIfAbsent(full, k -> new ArrayList<>()).add(new Object[] {f, key[1]});
        }
        Map<Long, List<Long>> groups = new HashMap<>();
        for (List<Object[]> candidates : byKey.values()) {
            candidates.sort((x, y) -> Long.compare(
                    ((CurseForgeFile) x[0]).fileDate().getEpochSecond(),
                    ((CurseForgeFile) y[0]).fileDate().getEpochSecond()));
            for (int i = 0; i + 1 < candidates.size(); i++) {
                CurseForgeFile a = (CurseForgeFile) candidates.get(i)[0];
                CurseForgeFile b = (CurseForgeFile) candidates.get(i + 1)[0];
                long ad = a.fileDate().getEpochSecond(), bd = b.fileDate().getEpochSecond();
                if (candidates.get(i)[1].equals(candidates.get(i + 1)[1]) || bd - ad > RELEASE_WINDOW_SECONDS) continue;
                if (i > 0 && ((CurseForgeFile) candidates.get(i - 1)[0]).fileDate().getEpochSecond() - ad > -RELEASE_WINDOW_SECONDS) continue;
                if (i + 2 < candidates.size() && ((CurseForgeFile) candidates.get(i + 2)[0]).fileDate().getEpochSecond() - bd < RELEASE_WINDOW_SECONDS) continue;
                List<Long> pair = new ArrayList<>(2);
                pair.add(Math.min(a.id(), b.id()));
                pair.add(Math.max(a.id(), b.id()));
                groups.put(a.id(), Collections.unmodifiableList(pair));
                groups.put(b.id(), Collections.unmodifiableList(pair));
                i++;
            }
        }
        return groups;
    }

    private static Object[] releaseKey(String fileName) {
        if (fileName == null) return null;
        String name = fileName.replace('\\', '/');
        name = name.substring(name.lastIndexOf('/') + 1).toLowerCase(Locale.ROOT);
        if (!name.endsWith(".mcpack")) return null;
        name = name.substring(0, name.length() - ".mcpack".length());
        List<String> words = new ArrayList<>();
        int side = 0;
        Matcher m = WORD.matcher(name);
        while (m.find()) {
            String w = m.group();
            Integer s = SIDE_WORDS.get(w);
            if (s != null) {
                if (side != 0 && side != s) return null;
                side = s;
                continue;
            }
            if (w.equals("pack") || VERSION_WORD.matcher(w).matches()) continue;
            words.add(w);
        }
        if (side == 0 || words.isEmpty()) return null;
        return new Object[] {String.join(" ", words), side};
    }
}
