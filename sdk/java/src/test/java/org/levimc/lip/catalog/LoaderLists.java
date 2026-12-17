package org.levimc.lip.catalog;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.versions.Versions;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** Loader lists for tests, read from a file of LeviLamina written for them. */
public final class LoaderLists {
    private LoaderLists() {
    }

    public static String file(Map<String, List<String>> games) {
        Map<String, List<String>> builds = new LinkedHashMap<>();
        for (Map.Entry<String, List<String>> e : games.entrySet()) {
            for (String v : e.getValue()) builds.computeIfAbsent(v, k -> new ArrayList<>()).add(e.getKey());
        }
        List<String> versions = new ArrayList<>(builds.keySet());
        versions.sort((a, b) -> -Versions.compare(a, b));
        JsonArray list = new JsonArray();
        for (String v : versions) {
            JsonObject version = new JsonObject();
            version.addProperty("version", v);
            JsonObject b = new JsonObject();
            JsonArray client = new JsonArray();
            for (String g : builds.get(v)) client.add(g);
            b.add("client", client);
            version.add("builds", b);
            list.add(version);
        }
        JsonObject d = new JsonObject();
        d.addProperty("id", SourceChecks.LEVILAMINA);
        d.add("versions", list);
        return d.toString();
    }

    public static LoaderList of(Map<String, List<String>> games) {
        return LoaderList.fromDetail(CatalogOps.parseDetailJson(file(games)));
    }
}
