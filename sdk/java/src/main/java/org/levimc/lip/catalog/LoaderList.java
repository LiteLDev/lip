package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

import org.levimc.lip.internal.ClientVersionsCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;

/** Client loader list mapping client game builds to LeviLamina versions (prot/lip-catalog.7.scd). */
public final class LoaderList {
    static final LoaderList EMPTY = new LoaderList(Collections.<String, List<String>>emptyMap(),
            Collections.<String, List<String>>emptyMap());

    private final Map<String, List<String>> games;
    private final Map<String, List<String>> byNumbers;

    private LoaderList(Map<String, List<String>> games, Map<String, List<String>> byNumbers) {
        this.games = Collections.unmodifiableMap(games);
        this.byNumbers = byNumbers;
    }

    static LoaderList fromDetail(Detail detail) {
        if (detail == null || detail.versions().isEmpty()) return EMPTY;
        Map<String, List<String>> games = new LinkedHashMap<>();
        Map<String, List<String>> byNumbers = new LinkedHashMap<>();
        for (DetailVersion v : detail.versions()) {
            String version = SourceChecks.trim(v == null ? null : v.version());
            if (version.isEmpty() || v.clientBuilds().isEmpty()) continue;
            for (String b : v.clientBuilds()) {
                String key = ClientVersionsCore.gameKey(b);
                if (key == null) continue;
                List<String> list = games.computeIfAbsent(b, k -> new ArrayList<>());
                if (!list.contains(version)) list.add(version);
                List<String> equal = byNumbers.computeIfAbsent(key, k -> new ArrayList<>());
                if (!equal.contains(version)) equal.add(version);
            }
        }
        for (Map.Entry<String, List<String>> e : games.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        for (Map.Entry<String, List<String>> e : byNumbers.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        return new LoaderList(games, byNumbers);
    }

    static LoaderList fromMap(Map<String, List<String>> map) {
        if (map == null || map.isEmpty()) return EMPTY;
        Map<String, List<String>> games = new LinkedHashMap<>();
        Map<String, List<String>> byNumbers = new LinkedHashMap<>();
        for (Map.Entry<String, List<String>> e : map.entrySet()) {
            String b = e.getKey();
            String key = ClientVersionsCore.gameKey(b);
            if (key == null) continue;
            List<String> vs = e.getValue() == null ? Collections.<String>emptyList() : e.getValue();
            List<String> list = games.computeIfAbsent(b, k -> new ArrayList<>());
            List<String> equal = byNumbers.computeIfAbsent(key, k -> new ArrayList<>());
            for (String v : vs) {
                if (v == null || v.trim().isEmpty()) continue;
                if (!list.contains(v)) list.add(v);
                if (!equal.contains(v)) equal.add(v);
            }
        }
        for (Map.Entry<String, List<String>> e : games.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        for (Map.Entry<String, List<String>> e : byNumbers.entrySet()) e.setValue(Collections.unmodifiableList(e.getValue()));
        return new LoaderList(games, byNumbers);
    }

    public List<String> versions(String game) {
        String key = ClientVersionsCore.gameKey(game);
        List<String> v = key == null ? null : byNumbers.get(key);
        return v == null ? Collections.<String>emptyList() : v;
    }

    public List<String> games() {
        List<String> out = new ArrayList<>(games.keySet());
        out.sort((a, b) -> {
            int c = VersionsInternal.compareVersions(
                    VersionsInternal.normalizeSemverInput(a),
                    VersionsInternal.normalizeSemverInput(b));
            return c != 0 ? -c : -a.compareTo(b);
        });
        return Collections.unmodifiableList(out);
    }

    boolean isEmpty() {
        return games.isEmpty();
    }

    @Override
    public boolean equals(Object o) {
        return o instanceof LoaderList && games.equals(((LoaderList) o).games);
    }

    @Override
    public int hashCode() {
        return games.hashCode();
    }
}
