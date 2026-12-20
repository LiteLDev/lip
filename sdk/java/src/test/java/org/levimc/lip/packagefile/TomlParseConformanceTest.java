package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;
import org.levimc.lip.internal.toml.*;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.JsonSame;
import org.levimc.lip.KnownFailures;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Base64;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Reading TOML (protocol/lip-protocol.7.scd, "TOML files"), against tests/sdk/conformance/parse/tomlparse.jsonl.gz: an input of kind
 * {@code OK} must read as the JSON value of its {@code out}, and one of kind {@code ERR} must be rejected. The messages
 * of the failures are not compared: those of the fixture are lip's. A case is {@code tomlparse:} followed by
 * {@link KnownFailures#hash} of its input, as base64.
 */
public class TomlParseConformanceTest {
    @Test
    public void readsEveryInputAsTheFixtureSays() {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        for (JsonElement line : Conformance.jsonLines("parse/tomlparse.jsonl.gz")) {
            JsonObject row = line.getAsJsonObject();
            String in = row.get("in").getAsString();
            String id = "tomlparse:" + KnownFailures.hash(in);
            cases.add(id);
            byte[] input = Base64.getDecoder().decode(in);
            boolean ok = row.get("kind").getAsString().equals("OK");
            String out = row.get("out").getAsString();

            JsonObject got = null;
            String error = null;
            try {
                got = TomlJson.parse(input);
            } catch (RuntimeException e) {
                error = e.getClass().getSimpleName() + ": " + e.getMessage();
            }
            String text = new String(input, StandardCharsets.UTF_8);
            if (ok && got == null) {
                failures.put(id, "rejects valid TOML " + quote(text) + " (" + error + "), which reads as " + out);
            } else if (ok && !JsonSame.same(got, TextFormats.parseJson(out.getBytes(StandardCharsets.UTF_8)))) {
                failures.put(id, "reads TOML " + quote(text) + " as " + got + ", not " + out);
            } else if (!ok && got != null) {
                failures.put(id, "accepts TOML " + quote(text) + " as " + got + ", which is rejected: " + out);
            }
        }
        KnownFailures.check("tomlparse", cases, failures, 9000);
    }

    /** {@code s} as a JSON string, so that its white space shows. */
    static String quote(String s) {
        return new GsonBuilder().disableHtmlEscaping().create().toJson(s);
    }
}
