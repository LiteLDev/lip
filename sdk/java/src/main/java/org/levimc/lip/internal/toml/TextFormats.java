package org.levimc.lip.internal.toml;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;
import com.google.gson.Strictness;
import com.google.gson.stream.JsonReader;
import com.google.gson.stream.JsonToken;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.StringReader;
import java.math.BigDecimal;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;

/**
 * JSON files and atomic writes (protocol/lip-protocol.7.scd, "Files"): JSON files are UTF-8 with no two members of the
 * same name in an object; a file is written atomically through {@code <name>.tmp}. Syntax errors are
 * {@link IllegalArgumentException}. TOML files are {@link TomlJson}. Not part of the API of the SDK.
 */
public final class TextFormats {
    private TextFormats() {
    }

    /** Decodes strict UTF-8 (a leading byte order mark is dropped). */
    public static String utf8(byte[] data) {
        try {
            String s = StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(data)).toString();
            return s.startsWith("\uFEFF") ? s.substring(1) : s;
        } catch (CharacterCodingException e) {
            throw new IllegalArgumentException("not valid UTF-8");
        }
    }

    /** Reads a JSON file. */
    public static JsonElement parseJson(byte[] data) {
        try (JsonReader r = new JsonReader(new StringReader(utf8(data)))) {
            r.setStrictness(Strictness.STRICT);
            JsonElement v = readJson(r);
            if (r.peek() != JsonToken.END_DOCUMENT) throw new IllegalArgumentException("data after the JSON value");
            return v;
        } catch (IOException | IllegalStateException | NumberFormatException e) {
            throw new IllegalArgumentException("not valid JSON: " + e.getMessage());
        }
    }

    private static JsonElement readJson(JsonReader r) throws IOException {
        switch (r.peek()) {
            case BEGIN_OBJECT: {
                JsonObject o = new JsonObject();
                r.beginObject();
                while (r.hasNext()) {
                    String name = r.nextName();
                    if (o.has(name)) throw new IllegalArgumentException("duplicate member '" + name + "'");
                    o.add(name, readJson(r));
                }
                r.endObject();
                return o;
            }
            case BEGIN_ARRAY: {
                JsonArray a = new JsonArray();
                r.beginArray();
                while (r.hasNext()) a.add(readJson(r));
                r.endArray();
                return a;
            }
            case STRING: return new JsonPrimitive(r.nextString());
            case NUMBER: return new JsonPrimitive(new BigDecimal(r.nextString()));
            case BOOLEAN: return new JsonPrimitive(r.nextBoolean());
            case NULL: r.nextNull(); return JsonNull.INSTANCE;
            default: throw new IllegalArgumentException("unexpected " + r.peek());
        }
    }

    /** Writes data to file through a synced temporary file and an atomic rename, creating the parent directory. */
    public static void writeAtomically(File file, byte[] data) throws IOException {
        File dir = file.getAbsoluteFile().getParentFile();
        if (dir != null && !dir.isDirectory() && !dir.mkdirs()) throw new IOException("cannot create " + dir);
        File tmp = new File(file.getPath() + ".tmp");
        try (FileOutputStream out = new FileOutputStream(tmp)) {
            out.write(data);
            out.getFD().sync();
        }
        Files.move(tmp.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
    }
}
