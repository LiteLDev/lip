package org.levimc.lip.internal.engine;

import org.levimc.lip.InstalledPackage;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.List;

/** A package of the state file with what the engine knows of it besides its {@link InstalledPackage}. */
final class InstalledRecord {
    private final StateFile.Pkg pkg;
    private final InstalledPackage shown;

    InstalledRecord(StateFile.Pkg p) {
        pkg = p;
        JsonObject manifest = p.manifest.json;
        JsonObject info = manifest.has("info") && manifest.get("info").isJsonObject() ? manifest.getAsJsonObject("info") : null;
        List<String> tags = new ArrayList<>();
        JsonElement tagList = info == null ? null : info.get("tags");
        if (tagList != null && tagList.isJsonArray()) {
            for (JsonElement tag : tagList.getAsJsonArray()) {
                if (tag.isJsonPrimitive() && tag.getAsJsonPrimitive().isString()) tags.add(tag.getAsString());
            }
        }
        shown = new InstalledPackage(p.identity(), p.manifest.id, p.variant, p.manifest.version, infoString(info, "name"),
                infoString(info, "description"), infoString(info, "logo"), tags, p.explicit, p.ref, p.files, p.assetData);
    }

    private static String infoString(JsonObject info, String member) {
        JsonElement v = info == null ? null : info.get(member);
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    /** The package as the SDK gives it. */
    InstalledPackage shown() { return shown; }

    String identity() { return shown.identity(); }
    String version() { return shown.version(); }
    boolean explicit() { return pkg.explicit; }
    String source() { return pkg.ref; }
    String commit() { return pkg.commit; }
    JsonObject manifest() { return pkg.manifest.json; }

    boolean fromToothJson() {
        JsonElement readFrom = manifest().get(Resolver.READ_FROM);
        return readFrom != null && readFrom.isJsonPrimitive() && ToothCompat.FILE.equals(readFrom.getAsString());
    }
}
