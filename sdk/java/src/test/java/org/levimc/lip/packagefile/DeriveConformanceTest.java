package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;
import org.levimc.lip.internal.toml.*;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.JsonSame;
import org.levimc.lip.KnownFailures;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * The package file read from a tooth.json (lip-compatibility(7), "tooth.json"), against
 * tests/sdk/conformance/migrate/derive.jsonl.gz: for each tooth.json and environment (with the tag version, when given, as the
 * version of the package), the package file, compared as the JSON value of its TOML, or a failure; the kind of the
 * failure is not compared. A case is {@code derive:} followed by the name of the row, its side and platform, and
 * {@code tag} and the tag version when given, separated by spaces.
 */
public class DeriveConformanceTest {
    @Test
    public void readsEveryToothJsonAsTheFixtureSays() {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        int rows = 0;
        for (JsonElement line : Conformance.jsonLines("migrate/derive.jsonl.gz")) {
            JsonObject row = line.getAsJsonObject();
            rows++;
            String name = row.get("name").getAsString();
            byte[] tooth = row.get("tooth").getAsString().getBytes(StandardCharsets.UTF_8);
            for (JsonElement r : row.getAsJsonArray("results")) {
                JsonObject result = r.getAsJsonObject();
                String side = result.get("side").getAsString(), platform = result.get("platform").getAsString();
                String tag = string(result, "tag"), toml = string(result, "toml"), err = string(result, "err");
                String id = "derive:" + name + " " + side + " " + platform + (tag == null ? "" : " tag " + tag);
                cases.add(id);

                JsonObject got = null;
                String failure = null;
                try {
                    got = PackageFileParser.parseToothJson(tooth, side, platform, tag).json;
                } catch (RuntimeException e) {
                    failure = e.getClass().getSimpleName() + ": " + e.getMessage();
                }
                if (toml != null && got == null) {
                    failures.put(id, "fails (" + failure + "), but reads as\n" + toml);
                } else if (toml != null && !JsonSame.same(got, TomlJson.parse(toml.getBytes(StandardCharsets.UTF_8)))) {
                    failures.put(id, "reads as " + got + ", not as\n" + toml);
                } else if (toml == null && got != null) {
                    failures.put(id, "reads as " + got + ", but fails (" + err + ")");
                }
            }
        }
        if (rows < 400) throw new AssertionError("only " + rows + " rows of the fixture were read");
        KnownFailures.check("derive", cases, failures, 2000);
    }

    private static String string(JsonObject o, String key) {
        JsonElement v = o.get(key);
        return v == null || v.isJsonNull() ? null : v.getAsString();
    }
}
