package org.levimc.lip.modorder;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Conformance;
import org.levimc.lip.KnownFailures;
import org.levimc.lip.packagefile.PackageFile;
import org.levimc.lip.packagefile.StateFile;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * conformance/modorder/cases.json: writing, reading and the earlier files of LeviLauncher for Android
 * (lip-modorder(5)). A case is {@code modorder:} followed by its section and its description, separated by a colon.
 */
public class ModOrderConformanceTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static JsonObject fixture() {
        return Conformance.json("modorder/cases.json").getAsJsonObject();
    }

    private static List<String> strings(JsonElement e) {
        if (e == null || e.isJsonNull()) return null;
        List<String> out = new ArrayList<>();
        for (JsonElement s : e.getAsJsonArray()) out.add(s.getAsString());
        return out;
    }

    @Test
    public void writing() throws Exception {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        for (JsonElement e : fixture().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String id = "modorder:cases:" + c.get("description").getAsString();
            cases.add(id);
            JsonElement state = c.get("state");
            StateFile s = null;
            if (state != null && !state.isJsonNull()) {
                java.io.File dir = java.nio.file.Files.createTempDirectory("modorder-conf").toFile();
                java.io.File lipDir = new java.io.File(dir, ".lip");
                lipDir.mkdirs();
                java.nio.file.Files.write(new java.io.File(lipDir, "state.json").toPath(),
                        state.toString().getBytes(StandardCharsets.UTF_8));
                s = PackageFile.readState(dir);
            }
            List<String> want = strings(c.get("order"));
            List<String> got = ModOrder.order(strings(c.get("directories")), s, strings(c.get("preferred")));
            if (!want.equals(got)) failures.put(id, "order " + got + ", not " + want);

            // The same through the files of an instance, where its file system tells the directories apart (one that
            // ignores case does not).
            File instance = tmp.newFolder();
            for (String d : strings(c.get("directories"))) new File(instance, "mods/" + d).mkdirs();
            List<String> made = ModOrder.folders(new File(instance, "mods"));
            if (!new HashSet<>(made).equals(new HashSet<>(strings(c.get("directories"))))) continue;
            if (s != null) {
                File stateFile = new File(instance, ".lip/state.json");
                stateFile.getParentFile().mkdirs();
                Files.write(stateFile.toPath(), state.toString().getBytes(StandardCharsets.UTF_8));
            }
            ModOrder.write(instance, strings(c.get("preferred")), null);
            byte[] written = Files.readAllBytes(new File(instance, "mods/" + ModOrder.FILE_NAME).toPath());
            if (!new String(written, StandardCharsets.UTF_8).equals(new String(ModOrder.content(want), StandardCharsets.UTF_8))) {
                failures.put(id, "writes " + new String(written, StandardCharsets.UTF_8));
            } else if (!want.equals(ModOrder.load(instance, null))) {
                failures.put(id, "loads " + ModOrder.load(instance, null) + " from what it wrote");
            }
        }
        KnownFailures.check("modorder:cases", cases, failures, 1);
    }

    @Test
    public void reading() {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        for (JsonElement e : fixture().getAsJsonArray("reading")) {
            JsonObject c = e.getAsJsonObject();
            String id = "modorder:reading:" + c.get("description").getAsString();
            cases.add(id);
            JsonElement file = c.get("file");
            byte[] data = file == null || file.isJsonNull() ? null : file.getAsString().getBytes(StandardCharsets.UTF_8);
            List<String> want = strings(c.get("load"));
            List<String> got = ModOrder.loadOrder(strings(c.get("directories")), data);
            if (!want.equals(got)) failures.put(id, "loads " + got + ", not " + want);
        }
        KnownFailures.check("modorder:reading", cases, failures, 1);
    }

    @Test
    public void legacy() throws Exception {
        List<String> cases = new ArrayList<>();
        Map<String, String> failures = new LinkedHashMap<>();
        for (JsonElement e : fixture().getAsJsonArray("legacy")) {
            JsonObject c = e.getAsJsonObject();
            String id = "modorder:legacy:" + c.get("description").getAsString();
            cases.add(id);
            Map<String, byte[]> files = new HashMap<>();
            File mods = tmp.newFolder();
            for (Map.Entry<String, JsonElement> f : c.getAsJsonObject("files").entrySet()) {
                byte[] content = f.getValue().getAsString().getBytes(StandardCharsets.UTF_8);
                files.put(f.getKey(), content);
                Files.write(new File(mods, f.getKey()).toPath(), content);
            }
            JsonArray preferred = c.getAsJsonArray("preferred");
            List<String> want = strings(preferred);
            List<String> got = ModOrder.legacyPreferredFrom(files), read = ModOrder.legacyPreferred(mods);
            if (!want.equals(got)) failures.put(id, "legacyPreferredFrom " + got + ", not " + want);
            else if (!want.equals(read)) failures.put(id, "legacyPreferred " + read + ", not " + want);
        }
        KnownFailures.check("modorder:legacy", cases, failures, 1);
    }
}
