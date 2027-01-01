package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import okhttp3.OkHttpClient;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Progress;
import org.levimc.lip.ProgressStage;
import org.levimc.lip.ProgressUnit;
import org.levimc.lip.Reporter;

import java.io.File;
import java.io.IOException;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.TreeSet;

/**
 * tests/sdk/conformance/sdk/progress.json (lip-sdk(3), "Progress"): the stages and units of {@link Progress}, the members of its
 * record, the unknown total, and that the records of engine operations count in the units of their stage.
 */
public class ProgressConformanceTest {
    private static final JsonObject PROGRESS = Conformance.json("sdk/progress.json").getAsJsonObject();

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static List<String> strings(String member) {
        List<String> out = new ArrayList<>();
        for (JsonElement e : PROGRESS.getAsJsonArray(member)) out.add(e.getAsString());
        return out;
    }

    @Test
    public void stagesAndUnits() {
        List<String> stages = new ArrayList<>(), units = new ArrayList<>();
        for (ProgressStage s : ProgressStage.values()) stages.add(s.name().toLowerCase(java.util.Locale.ROOT));
        for (ProgressUnit u : ProgressUnit.values()) units.add(u.name().toLowerCase(java.util.Locale.ROOT));
        // INV-SDK-001: progress stages and units must match the shared vocabulary.
        assertEquals(strings("stages"), stages);
        assertEquals(strings("units"), units);
        assertEquals(new TreeSet<>(strings("stages")), new TreeSet<>(PROGRESS.getAsJsonObject("stageUnits").keySet()));
    }

    @Test
    public void theMembersOfTheRecord() {
        Set<String> accessors = new TreeSet<>();
        for (Method m : Progress.class.getDeclaredMethods()) {
            if (Modifier.isPublic(m.getModifiers()) && !Modifier.isStatic(m.getModifiers()) && m.getParameterCount() == 0
                    && !m.getName().equals("toString")) {
                // The member "package" is pkg(), "package" being a keyword of Java.
                accessors.add(m.getName().equals("pkg") ? "package" : m.getName());
            }
        }
        // REQ-SDK-002, INV-SDK-001: match the shared fields after Java's keyword mapping.
        assertEquals(new TreeSet<>(strings("fields")), accessors);
    }

    @Test
    public void anUnknownTotal() {
        long unknown = PROGRESS.get("unknownTotal").getAsLong();
        // INV-SDK-001: the same unknown total is reported in each SDK.
        assertEquals(unknown, new Progress("x", ProgressStage.DOWNLOAD, "", ProgressUnit.BYTES, 1, -1, false).total());
    }

    @Test
    public void theRecordsOfAnOperationCountInTheUnitsOfTheirStage() throws Exception {
        JsonObject stageUnits = PROGRESS.getAsJsonObject("stageUnits");
        List<Progress> records = Collections.synchronizedList(new ArrayList<>());
        Reporter recording = new Reporter() {
            @Override public void info(String message) { }
            @Override public void success(String message) { }
            @Override public void warning(String message) { }
            @Override public void error(String message) { }
            @Override public void progress(Progress p) { records.add(p); }
        };
        File ws = tmp.newFolder("ws");
        OkHttpClient offline = new OkHttpClient.Builder().addInterceptor(chain -> {
            throw new IOException("no network in this test: " + chain.request().url());
        }).build();
        Engine e = TestGame.on(new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")),
                offline, "android-arm64", null), "1.21.132.01").reporter(recording);
        File pkg = tmp.newFolder("Hand");
        Files.write(new File(pkg, "lip.toml").toPath(),
                TestHttps.toml("example.com/p/hand", "1.0.0",
                        "assets = [{ type = \"self\", place = [{ src = \"lib.so\", dest = \"lib.so\" }] }]")
                        .getBytes(StandardCharsets.UTF_8));
        Files.write(new File(pkg, "lib.so").toPath(), new byte[] {1});
        e.install(Collections.singletonList(pkg.getPath()), new OperationOptions(false, false, false), new Cancel());
        e.uninstall(Collections.singletonList("example.com/p/hand"), new OperationOptions(false, false, false), new Cancel());
        e.cacheClean(new Cancel());

        assertFalse(records.isEmpty());
        Set<String> seen = new LinkedHashSet<>();
        for (Progress p : records) {
            String stageName = p.stage().name().toLowerCase(java.util.Locale.ROOT);
            String unitName = p.unit().name().toLowerCase(java.util.Locale.ROOT);
            List<String> allowed = new ArrayList<>();
            for (JsonElement u : stageUnits.getAsJsonArray(stageName)) allowed.add(u.getAsString());
            assertTrue(p.toString(), allowed.contains(unitName));
            assertTrue(p.toString(), p.current() >= 0 && p.total() >= 0);
            seen.add(stageName);
        }
        assertTrue(seen.toString(), seen.contains("cache_clean"));
    }
}
