package org.levimc.lip.internal.content;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.Collection;
import java.util.HashSet;
import java.util.Set;
import java.util.regex.Pattern;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;

/**
 * What checking a {@code .mcmod} found: its mod folder name, or why it cannot be installed. A {@code .mcmod} is a ZIP
 * archive of exactly what goes into {@code mods/<name>/}: its manifest.json is at the root, {@code <name>} is the
 * manifest's "name" (as lip installs an mcmod asset), its "type" is "preload-native" and its "entry" a .so file of it.
 * Its files are installed unchanged, so the manifest must already be one the launcher loads.
 */
public final class McmodCheck {
    public static final String MANIFEST = "manifest.json";
    public static final String PRELOAD_NATIVE_TYPE = "preload-native";
    private static final Pattern MOD_NAME = Pattern.compile("[A-Za-z0-9][A-Za-z0-9._-]*");

    /** The mod folder name; null when the archive cannot be installed. */
    public final String modName;
    /** The path of its .so entry; null when the archive cannot be installed. */
    public final String entry;
    /** Its manifest.json; null when the archive cannot be installed. */
    public final JsonObject manifest;
    /** Why it cannot be installed; null when it can. */
    public final String problem;

    private McmodCheck(String modName, String entry, JsonObject manifest, String problem) {
        this.modName = modName;
        this.entry = entry;
        this.manifest = manifest;
        this.problem = problem;
    }

    public static McmodCheck invalid(String problem) {
        return new McmodCheck(null, null, null, problem);
    }

    /** Checks a .mcmod read as a stream. */
    public static McmodCheck check(InputStream archive) throws IOException {
        Set<String> files = new HashSet<>();
        byte[] manifestBytes = null;
        try (ZipInputStream zis = new ZipInputStream(archive)) {
            ZipEntry entry;
            while ((entry = zis.getNextEntry()) != null) {
                String raw = entry.getName().replace('\\', '/');
                String name = raw.endsWith("/") ? raw.substring(0, raw.length() - 1) : raw;
                if (name.equals("__MACOSX") || name.startsWith("__MACOSX/")) {
                    continue;
                }
                if (normalizeEntryPath(name) == null) {
                    return invalid("it has an unsafe path '" + raw + "'");
                }
                if (entry.isDirectory()) {
                    continue;
                }
                files.add(name);
                if (name.equals(MANIFEST)) {
                    manifestBytes = readAll(zis);
                }
            }
        } catch (IllegalArgumentException e) {
            return invalid("it is not a valid zip archive");
        }
        if (files.isEmpty()) {
            return invalid("it is not a zip archive or is empty");
        }
        return check(files, manifestBytes);
    }

    /**
     * Checks the listing of a .mcmod (or of any ZIP archive or folder that may be one): {@code files} are its file
     * paths, '/'-separated, and {@code manifestBytes} its root manifest.json (null when it has none).
     */
    public static McmodCheck check(Collection<String> files, byte[] manifestBytes) {
        if (manifestBytes == null) {
            return invalid("there is no manifest.json at the root of the archive");
        }
        JsonObject manifest;
        try {
            JsonElement parsed = JsonParser.parseString(new String(manifestBytes, StandardCharsets.UTF_8));
            manifest = parsed != null && parsed.isJsonObject() ? parsed.getAsJsonObject() : null;
        } catch (RuntimeException e) {
            manifest = null;
        }
        if (manifest == null) {
            return invalid("its manifest.json is not a JSON object");
        }
        String modName = jsonString(manifest, "name");
        if (modName == null || !MOD_NAME.matcher(modName).matches()) {
            return invalid("the \"name\" of its manifest.json must be a folder name "
                    + "(letters, digits, '.', '_' or '-', starting with a letter or digit)");
        }
        if (!PRELOAD_NATIVE_TYPE.equals(jsonString(manifest, "type"))) {
            return invalid("the \"type\" of its manifest.json must be \"" + PRELOAD_NATIVE_TYPE + "\"");
        }
        String entry = normalizeEntryPath(jsonString(manifest, "entry"));
        if (entry == null || !entry.endsWith(".so") || !files.contains(entry)) {
            return invalid("the \"entry\" of its manifest.json must name a .so file in the archive"
                    + " (a build of the mod for the client)");
        }
        return new McmodCheck(modName, entry, manifest, null);
    }

    /**
     * A relative archive path, '/'-separated and trimmed; null when it is empty, absolute, or has an empty, "." or
     * ".." segment.
     */
    public static String normalizeEntryPath(String entryPath) {
        if (entryPath == null) {
            return null;
        }
        String normalized = entryPath.trim().replace('\\', '/');
        if (normalized.isEmpty() || normalized.startsWith("/")) {
            return null;
        }
        for (String part : normalized.split("/")) {
            if (part.isEmpty() || ".".equals(part) || "..".equals(part)) {
                return null;
            }
        }
        return normalized;
    }

    private static String jsonString(JsonObject object, String key) {
        JsonElement value = object.get(key);
        return value != null && value.isJsonPrimitive() && value.getAsJsonPrimitive().isString()
                ? value.getAsString() : null;
    }

    private static byte[] readAll(InputStream in) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = in.read(buffer)) > 0) {
            out.write(buffer, 0, read);
        }
        return out.toByteArray();
    }
}
