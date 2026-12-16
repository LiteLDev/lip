package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.packagefile.TomlJson;

import java.io.File;
import java.io.IOException;

/**
 * The file formats of prot/lip-protocol.7.scd, "Files", under the names the engine and its neighbours call:
 * {@link org.levimc.lip.packagefile.TextFormats} (JSON files, atomic writes) and {@link TomlJson} (TOML files).
 * Syntax errors are {@link IllegalArgumentException}.
 */
public final class TextFormats {
    private TextFormats() {
    }

    public static String utf8(byte[] data) {
        return org.levimc.lip.packagefile.TextFormats.utf8(data);
    }

    public static JsonElement parseJson(byte[] data) {
        return org.levimc.lip.packagefile.TextFormats.parseJson(data);
    }

    public static void writeAtomically(File file, byte[] data) throws IOException {
        org.levimc.lip.packagefile.TextFormats.writeAtomically(file, data);
    }

    public static byte[] writeToml(JsonObject o) {
        return TomlJson.serializeToUtf8Bytes(o);
    }

    public static JsonObject parseToml(byte[] data) {
        return TomlJson.parse(data);
    }
}
