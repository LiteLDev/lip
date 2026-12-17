package org.levimc.lip.serverfiles;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParseException;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.internal.BedrockHelper;

/** Package-private helpers for allowlist.json and permissions.json. */
final class PlayerLists {
    static final String ALLOWLIST_FILE_NAME = "allowlist.json";
    static final String PERMISSIONS_FILE_NAME = "permissions.json";

    static final List<String> PERMISSIONS =
            Collections.unmodifiableList(Arrays.asList("operator", "member", "visitor"));

    private PlayerLists() {
    }

    static JsonArray parse(String text) {
        if (text == null) return new JsonArray();
        String t = text.startsWith("\uFEFF") ? text.substring(1) : text;
        JsonElement e = BedrockHelper.lenient(t.getBytes(StandardCharsets.UTF_8));
        if (e == null) throw new JsonParseException("The file is not valid JSON.");
        if (!e.isJsonArray()) throw new JsonParseException("The file does not hold an array.");
        return e.getAsJsonArray();
    }

    static String serialize(JsonArray list) {
        return new GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create().toJson(list) + "\n";
    }

    static void allow(JsonArray allowlist, String name, String xuid) {
        JsonObject player = new JsonObject();
        player.addProperty("ignoresPlayerLimit", false);
        player.addProperty("name", name);
        if (xuid != null && !xuid.isEmpty()) player.addProperty("xuid", xuid);
        allowlist.add(player);
    }

    static void setPermission(JsonArray permissions, String xuid, String permission) {
        if (xuid == null || xuid.isEmpty()) throw new IllegalArgumentException("A player of permissions.json has an xuid.");
        if (!PERMISSIONS.contains(permission)) throw new IllegalArgumentException("There is no permission " + permission + ".");
        for (JsonElement entry : permissions) {
            if (entry.isJsonObject() && text(entry, "xuid").equals(xuid)) {
                entry.getAsJsonObject().addProperty("permission", permission);
                return;
            }
        }
        JsonObject player = new JsonObject();
        player.addProperty("permission", permission);
        player.addProperty("xuid", xuid);
        permissions.add(player);
    }

    static String text(JsonElement entry, String member) {
        if (entry == null || !entry.isJsonObject()) return "";
        JsonElement v = entry.getAsJsonObject().get(member);
        return v instanceof JsonPrimitive && ((JsonPrimitive) v).isString() ? v.getAsString() : "";
    }
}
