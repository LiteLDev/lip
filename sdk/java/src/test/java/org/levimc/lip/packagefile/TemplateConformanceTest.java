package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;
import org.levimc.lip.internal.toml.*;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.KnownFailures;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Templates rendered with the members of a JSON object as their variables (lip-compatibility(7), "tooth.json"),
 * against tests/sdk/conformance/parse/templates.jsonl: a template with a {@code want} renders to it, and one with an
 * {@code err} fails; the kind of the failure is not compared. A case is {@code templates:} followed by
 * {@link KnownFailures#hash} of the template, a line feed and the model.
 */
public class TemplateConformanceTest {
    @Test
    public void rendersEveryTemplateAsTheFixtureSays() {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        for (JsonElement line : Conformance.jsonLines("parse/templates.jsonl")) {
            JsonObject row = line.getAsJsonObject();
            String template = row.get("template").getAsString(), model = row.get("model").getAsString();
            String want = string(row, "want"), err = string(row, "err");
            String id = "templates:" + KnownFailures.hash(template + "\n" + model);
            cases.add(id);

            String got = null, failure = null;
            try {
                got = PackageTemplates.render(template, JsonParser.parseString(model).getAsJsonObject());
            } catch (RuntimeException e) {
                failure = e.getClass().getSimpleName() + ": " + e.getMessage();
            }
            String what = TomlParseConformanceTest.quote(template) + " with " + model;
            if (err == null && failure != null) {
                failures.put(id, what + " fails (" + failure + "), but renders " + TomlParseConformanceTest.quote(want));
            } else if (err == null && !want.equals(got)) {
                failures.put(id, what + " renders " + TomlParseConformanceTest.quote(got) + ", not "
                        + TomlParseConformanceTest.quote(want));
            } else if (err != null && failure == null) {
                failures.put(id, what + " renders " + TomlParseConformanceTest.quote(got) + ", but fails with " + err);
            }
        }
        KnownFailures.check("templates", cases, failures, 100);
    }

    private static String string(JsonObject o, String key) {
        JsonElement v = o.get(key);
        return v == null || v.isJsonNull() ? null : v.getAsString();
    }
}
