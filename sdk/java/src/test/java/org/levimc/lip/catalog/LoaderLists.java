package org.levimc.lip.catalog;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** Loader lists for tests, read from a file of LeviLamina written for them ({@link LoaderDb#fromDetail}). */
public final class LoaderLists {
    private LoaderLists() {
    }

    /**
     * The file of LeviLamina whose versions are those of games, each once and the newest first (as the catalogue
     * lists them), each with the games that list it as the {@code client} of its {@code builds}.
     */
    public static String file(Map<String, List<String>> games) {
        Map<String, List<String>> builds = new LinkedHashMap<>();
        for (Map.Entry<String, List<String>> e : games.entrySet()) {
            for (String v : e.getValue()) builds.computeIfAbsent(v, k -> new ArrayList<>()).add(e.getKey());
        }
        List<String> versions = new ArrayList<>(builds.keySet());
        versions.sort((a, b) -> -CatalogModels.Versions.compare(a, b));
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
        d.addProperty("id", LoaderDbClient.LEVILAMINA_ID);
        d.add("versions", list);
        return d.toString();
    }

    /** The loader list of {@link #file}. */
    public static LoaderDb of(Map<String, List<String>> games) {
        return LoaderDb.fromDetail(CatalogModels.Detail.parse(file(games)));
    }
}
