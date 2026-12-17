package org.levimc.lip.serverfiles;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParseException;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.modconfig.ConfigException;
import org.levimc.lip.modconfig.ConfigFiles;
import org.levimc.lip.modconfig.ConfigParser;

/**
 * allowlist.json and permissions.json of the server (lip-tui(1), "Configuration"): arrays of objects, read as [] when
 * the file does not exist. Pure text: reading and writing the files is the caller's.
 */
public final class PlayerLists {
    public static final String ALLOWLIST_FILE_NAME = "allowlist.json";
    public static final String PERMISSIONS_FILE_NAME = "permissions.json";

    /** The permissions a player of permissions.json may have. */
    public static final List<String> PERMISSIONS =
            Collections.unmodifiableList(Arrays.asList("operator", "member", "visitor"));

    private PlayerLists() {
    }

    /**
     * Reads one of the lists, which may hold comments and trailing commas; null text is a file that does not exist.
     * Throws JsonParseException when it is not JSON or not an array.
     */
    public static JsonArray parse(String text) {
        if (text == null) return new JsonArray();
        String t = text.startsWith("﻿") ? text.substring(1) : text;
        JsonElement e;
        try {
            e = ConfigParser.parse(ConfigFiles.FORMAT_JSON, t);
        } catch (ConfigException ex) {
            throw new JsonParseException(ex.getMessage(), ex);
        }
        if (e == null || !e.isJsonArray()) throw new JsonParseException("The file does not hold an array.");
        return e.getAsJsonArray();
    }

    /** The text of a list as the file holds it, ending with a line break. */
    public static String serialize(JsonArray list) {
        return ConfigParser.writeJson(list);
    }

    /** Adds a player to the allowlist, as the server writes one; an empty {@code xuid} is left out. */
    public static void allow(JsonArray allowlist, String name, String xuid) {
        JsonObject player = new JsonObject();
        player.addProperty("ignoresPlayerLimit", false);
        player.addProperty("name", name);
        if (xuid != null && !xuid.isEmpty()) player.addProperty("xuid", xuid);
        allowlist.add(player);
    }

    /**
     * Gives a player a permission: changes the entry with the xuid, or adds one. Throws IllegalArgumentException when
     * {@code permission} is not one of {@link #PERMISSIONS}, or {@code xuid} is null or empty.
     */
    public static void setPermission(JsonArray permissions, String xuid, String permission) {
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

    /** The string member of an entry; "" when it has none. */
    public static String text(JsonElement entry, String member) {
        if (entry == null || !entry.isJsonObject()) return "";
        JsonElement v = entry.getAsJsonObject().get(member);
        return v instanceof JsonPrimitive && ((JsonPrimitive) v).isString() ? v.getAsString() : "";
    }
}
