package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.OperationOptions;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.toml.TextFormats;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;

import okhttp3.OkHttpClient;

/**
 * Rewriting the state file keeps {@code overrides} and the members that state.json(5) does not describe of the
 * packages that an operation keeps installed (state.json(5), "Members").
 */
public class StateFilePreservationTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static final String BACKUP = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static final String OVERRIDES = "[{\"path\":\"mods/b/x.txt\",\"owner\":\"github.com/a/b\",\"backup\":\"" + BACKUP
            + "\",\"executable\":true},{\"path\":\"y.txt\",\"owner\":\"github.com/a/c#v\",\"backup\":\"" + BACKUP + "\"}]";

    private static String manifest(String id) {
        return "{\"format\":4,\"id\":\"" + id + "\",\"version\":\"1.0.0\",\"x-levilauncher-read-from\":\"lip.toml\","
                + "\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\"}]}}";
    }

    private static JsonObject json(byte[] data) {
        return TextFormats.parseJson(data).getAsJsonObject();
    }

    @Test
    public void roundTripKeepsOverridesAndUnknownMembers() throws Exception {
        String state = "{\"format\":4,\"side\":\"client\",\"platform\":\"android-arm64\",\"packages\":[{\"manifest\":"
                + manifest("github.com/a/p") + ",\"variant\":\"\",\"explicit\":true,\"ref\":\"github.com/a/p\",\"files\":[\"p.txt\"],"
                + "\"hooks_confirmed\":\"" + BACKUP + "\",\"overrides\":" + OVERRIDES + ",\"x-extra\":{\"k\":[1,2]}}],"
                + "\"x-top\":\"kept\"}";
        StateFile s = StateFile.parse(state.getBytes(StandardCharsets.UTF_8));
        assertEquals(2, s.packages.get(0).overrides.size());
        JsonObject back = json(s.toJson());
        assertEquals(json(state.getBytes(StandardCharsets.UTF_8)), back);
        // The members it describes come first, in its order.
        String text = new String(s.toJson(), StandardCharsets.UTF_8);
        assertTrue(text, text.indexOf("\"hooks_confirmed\"") < text.indexOf("\"overrides\"")
                && text.indexOf("\"overrides\"") < text.indexOf("\"x-extra\"")
                && text.indexOf("\"packages\"") < text.indexOf("\"x-top\""));

        // A package kept by an operation keeps them; one it installs anew records none.
        StateFile.Pkg kept = s.packages.get(0).kept(false, "file:///p");
        StateFile next = s.with(Arrays.asList(kept,
                new StateFile.Pkg(Manifest.of(json(manifest("github.com/a/q").getBytes(StandardCharsets.UTF_8))), "", true,
                        "github.com/a/q", null, Collections.singletonList("q.txt"))));
        JsonObject written = json(next.toJson());
        JsonObject p = written.getAsJsonArray("packages").get(0).getAsJsonObject();
        assertEquals(TextFormats.parseJson(OVERRIDES.getBytes(StandardCharsets.UTF_8)), p.get("overrides"));
        assertEquals(BACKUP, p.get("hooks_confirmed").getAsString());
        assertEquals("file:///p", p.get("ref").getAsString());
        assertFalse(p.get("explicit").getAsBoolean());
        assertTrue(p.has("x-extra"));
        assertEquals("kept", written.get("x-top").getAsString());
        assertEquals("lip.toml", p.getAsJsonObject("manifest").get("x-levilauncher-read-from").getAsString());
        JsonObject q = written.getAsJsonArray("packages").get(1).getAsJsonObject();
        assertFalse(q.has("overrides"));
        assertNull(next.packages.get(1).overrides);
    }

    @Test
    public void rejectsInvalidOverrides() {
        String head = "{\"format\":4,\"side\":\"client\",\"platform\":\"android-arm64\",\"packages\":[{\"manifest\":"
                + manifest("github.com/a/p") + ",\"variant\":\"\",\"explicit\":true,\"ref\":\"r\",\"files\":[],\"overrides\":";
        for (String bad : new String[] {"{}", "[1]", "[{\"path\":\"a\",\"owner\":\"o\"}]",
                "[{\"path\":\"a\",\"owner\":\"o\",\"backup\":\"ABC\"}]", "[{\"path\":1,\"owner\":\"o\",\"backup\":\"" + BACKUP + "\"}]",
                "[{\"path\":\"a\",\"owner\":\"o\",\"backup\":\"" + BACKUP + "\",\"executable\":\"yes\"}]"}) {
            try {
                StateFile.parse((head + bad + "}]}").getBytes(StandardCharsets.UTF_8));
                fail(bad);
            } catch (PackageException e) {
                assertEquals(PackageException.Kind.INVALID_WORKSPACE, e.kind);
            }
        }
    }

    /** Uninstalling a package rewrites the state file; the package left installed keeps its overrides. */
    @Test
    public void uninstallKeepsOverridesOfTheOtherPackages() throws Exception {
        File ws = tmp.newFolder("ws");
        Engine engine = new Engine(ws, new Cache(new File(tmp.getRoot(), "cache")),
                new OkHttpClient(), "android-arm64", null);
        Reporter listener = HostInternals.NOOP_REPORTER;
        String a = local("a", "example.com/p/a", "a.txt"), b = local("b", "example.com/p/b", "b.txt");
        engine.reporter(listener).install(Arrays.asList(a, b), new OperationOptions(false, false, false), new Cancel());

        File stateFile = new File(ws, StateFile.PATH);
        JsonObject state = json(Files.readAllBytes(stateFile.toPath()));
        JsonArray packages = state.getAsJsonArray("packages");
        assertEquals(2, packages.size());
        JsonElement overrides = TextFormats.parseJson(OVERRIDES.getBytes(StandardCharsets.UTF_8));
        for (JsonElement e : packages) {
            JsonObject p = e.getAsJsonObject();
            if (p.getAsJsonObject("manifest").get("id").getAsString().equals("example.com/p/a")) {
                p.add("overrides", overrides);
                p.addProperty("x-extra", true);
            }
        }
        state.addProperty("x-top", 1);
        Files.write(stateFile.toPath(), state.toString().getBytes(StandardCharsets.UTF_8));

        engine.reporter(listener).uninstall(Collections.singletonList("example.com/p/b"), new OperationOptions(false, false, false), new Cancel());
        JsonObject after = json(Files.readAllBytes(stateFile.toPath()));
        assertEquals(1, after.getAsJsonArray("packages").size());
        JsonObject kept = after.getAsJsonArray("packages").get(0).getAsJsonObject();
        assertEquals("example.com/p/a", kept.getAsJsonObject("manifest").get("id").getAsString());
        assertEquals(overrides, kept.get("overrides"));
        assertTrue(kept.get("x-extra").getAsBoolean());
        assertEquals(1, after.get("x-top").getAsInt());
    }

    /** A local directory package that places {@code file}; returns its path. */
    private String local(String dir, String id, String file) throws Exception {
        File d = tmp.newFolder(dir);
        Files.write(new File(d, "lip.toml").toPath(), TestHttps.toml(id, "1.0.0",
                "assets = [{ type = \"self\", place = [{ src = \"" + file + "\", dest = \"" + file + "\" }] }]")
                .getBytes(StandardCharsets.UTF_8));
        Files.write(new File(d, file).toPath(), file.getBytes(StandardCharsets.UTF_8));
        return d.getPath();
    }
}
