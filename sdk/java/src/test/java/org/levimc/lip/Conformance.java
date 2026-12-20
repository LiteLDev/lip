package org.levimc.lip;

import com.google.gson.JsonElement;
import com.google.gson.JsonParser;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.Reader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.List;
import java.util.zip.GZIPInputStream;

/**
 * The shared fixtures of the repository's tests/sdk/conformance/ directory, which every SDK must pass. The build sets the
 * system property {@code lip.conformance} to it; without it, {@code ../../tests/sdk/conformance} of the working directory.
 */
public final class Conformance {
    private Conformance() {
    }

    public static File dir() {
        String p = System.getProperty("lip.conformance");
        File d = p != null && !p.isEmpty() ? new File(p) : new File("../../tests/sdk/conformance");
        if (!d.isDirectory()) throw new IllegalStateException("no conformance directory at " + d.getAbsolutePath());
        return d;
    }

    public static File file(String path) {
        return new File(dir(), path);
    }

    /** A JSON fixture, by its path below conformance/. */
    public static JsonElement json(String path) {
        try (Reader r = new InputStreamReader(Files.newInputStream(file(path).toPath()), StandardCharsets.UTF_8)) {
            return JsonParser.parseReader(r);
        } catch (IOException e) {
            throw new IllegalStateException("cannot read the fixture " + path, e);
        }
    }

    /** A text fixture, by its path below conformance/. */
    public static String text(String path) {
        try {
            return new String(Files.readAllBytes(file(path).toPath()), StandardCharsets.UTF_8);
        } catch (IOException e) {
            throw new IllegalStateException("cannot read the fixture " + path, e);
        }
    }

    /** The JSON values of a JSON Lines fixture (gzipped when its name ends with {@code .gz}), by its path below conformance/. */
    public static List<JsonElement> jsonLines(String path) {
        List<JsonElement> out = new ArrayList<>();
        try (InputStream raw = Files.newInputStream(file(path).toPath());
             InputStream in = path.endsWith(".gz") ? new GZIPInputStream(raw) : raw;
             BufferedReader r = new BufferedReader(new InputStreamReader(in, StandardCharsets.UTF_8))) {
            String line;
            while ((line = r.readLine()) != null) {
                if (!line.trim().isEmpty()) out.add(JsonParser.parseString(line));
            }
        } catch (IOException e) {
            throw new IllegalStateException("cannot read the fixture " + path, e);
        }
        return out;
    }
}
