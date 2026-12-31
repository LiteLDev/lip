package org.levimc.lip.config;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.LipException;
import org.levimc.lip.host.ConfigProvider;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.MemoryConfig;
import org.levimc.lip.host.Progress;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.host.TestEnvironment;

/** The configuration that the host stores (lip-sdk(3), "config"; config.toml(5)). */
public class ConfigStoreTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static final class Warnings implements Reporter {
        final List<String> list = new ArrayList<>();

        @Override public void info(String message) { }
        @Override public void success(String message) { }
        @Override public void warning(String message) { list.add(message); }
        @Override public void error(String message) { }
        @Override public void progress(Progress progress) { }
    }

    private static Host host(ConfigProvider provider, Reporter reporter) {
        return new Host(null, null, reporter, null, null, null, provider,
                new TestEnvironment("UTC", Collections.<String>emptyList()));
    }

    private static Map<String, String> values(JsonElement values) {
        Map<String, String> out = new TreeMap<>();
        for (Map.Entry<String, JsonElement> e : values.getAsJsonObject().entrySet()) {
            out.put(e.getKey(), e.getValue().isJsonNull() ? null : e.getValue().getAsString());
        }
        return out;
    }

    private static String text(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsString() : null;
    }

    // REQ-CFG-001, REQ-CFG-002, REQ-CFG-003, REQ-CFG-004, INV-SDK-001: the shared cases.
    @Test
    public void sharedCases() throws Exception {
        int count = 0;
        for (JsonElement element : Conformance.json("config/cases.json").getAsJsonObject().getAsJsonArray("store")) {
            JsonObject c = element.getAsJsonObject();
            String what = text(c, "description");
            count++;
            File ws = tmp.newFolder();
            MemoryConfig provider = null;
            if (!c.get("stored").isJsonNull()) {
                provider = new MemoryConfig();
                provider.user.putAll(values(c.getAsJsonObject("stored").get("user")));
                provider.workspace.putAll(values(c.getAsJsonObject("stored").get("workspace")));
            }
            Warnings warnings = new Warnings();
            // A path that is not normalized: the provider is given the absolute path of the workspace.
            File given = new File(ws, "../" + ws.getName());
            ConfigStore store = Config.open(host(provider, warnings), c.has("noWorkspace") ? null : given);
            Scope scope = text(c, "scope").equals("workspace") ? Scope.WORKSPACE : Scope.USER;
            String key = text(c, "key"), error = null;
            try {
                switch (text(c, "operation")) {
                    case "get":
                        assertEquals(what, text(c, "result"), store.get(scope, key, null));
                        break;
                    case "list":
                        Map<String, String> listed = new TreeMap<>();
                        for (Setting s : store.list(scope, null)) listed.put(s.key(), s.value());
                        assertEquals(what, values(c.get("result")), listed);
                        break;
                    case "set":
                        store.set(scope, key, text(c, "value"), null);
                        break;
                    case "delete":
                        store.delete(scope, key, null);
                        break;
                    default:
                        fail(what);
                }
            } catch (LipException e) {
                error = e.code();
            }
            assertEquals(what, text(c, "error"), error);

            List<String> keys = new ArrayList<>();
            if (c.has("warnings")) for (JsonElement k : c.getAsJsonArray("warnings")) keys.add(k.getAsString());
            assertEquals(what + ": " + warnings.list, keys.size(), warnings.list.size());
            for (int i = 0; i < keys.size(); i++) {
                assertTrue(what, warnings.list.get(i).contains(keys.get(i)));
                String stored = scope == Scope.USER ? provider.user.get(keys.get(i)) : provider.workspace.get(keys.get(i));
                assertTrue(what, !warnings.list.get(i).contains("'" + stored + "'"));
            }
            if (provider != null) {
                JsonObject after = c.getAsJsonObject(c.has("after") ? "after" : "stored");
                assertEquals(what, values(after.get("user")), provider.user);
                assertEquals(what, values(after.get("workspace")), provider.workspace);
                String of = scope == Scope.USER ? " user" : " " + ws.getAbsolutePath();
                if (error != null) assertTrue(what + ": " + provider.calls, provider.calls.isEmpty());
                for (String call : provider.calls) assertTrue(what + ": " + call, call.contains(of));
            }
            assertArrayEquals(what, new String[0], ws.list());
        }
        assertTrue(count >= 29);
    }

    // REQ-CFG-001: the configuration file of lip in the workspace says nothing to the SDK.
    @Test
    public void configurationFilesAreNotRead() throws Exception {
        File ws = tmp.newFolder();
        File file = new File(ws, ".lip/config.toml");
        assertTrue(file.getParentFile().mkdir());
        byte[] text = "format = 4\nrestart = \"on-failure\"\n".getBytes(StandardCharsets.UTF_8);
        Files.write(file.toPath(), text);
        ConfigStore store = Config.open(host(new MemoryConfig(), null), ws);
        assertEquals("never", store.get(Scope.WORKSPACE, Config.RESTART, null));
        store.set(Scope.WORKSPACE, Config.RESTART, "never", null);
        assertArrayEquals(text, Files.readAllBytes(file.toPath()));
    }

    private interface Operation {
        void run() throws LipException;
    }

    private static List<Operation> operations(ConfigStore store, Cancel cancel) {
        return Arrays.asList(
                () -> store.get(Scope.USER, Config.LANGUAGE, cancel),
                () -> store.list(Scope.USER, cancel),
                () -> store.set(Scope.USER, Config.LANGUAGE, "en", cancel),
                () -> store.delete(Scope.USER, Config.LANGUAGE, cancel));
    }

    // REQ-CFG-007: the error of the host reaches the caller.
    @Test
    public void failureOfTheProvider() {
        MemoryConfig provider = new MemoryConfig();
        provider.failure = new LipException("ERR_HOST_CONFIG", "no settings");
        for (Operation operation : operations(Config.open(host(provider, null), null), null)) {
            try {
                operation.run();
                fail();
            } catch (LipException e) {
                assertSame(provider.failure, e);
            }
        }
    }

    @Test
    public void aCancelledOperationCallsNoProvider() {
        MemoryConfig provider = new MemoryConfig();
        Cancel cancel = new Cancel();
        cancel.cancel();
        for (Operation operation : operations(Config.open(host(provider, null), null), cancel)) {
            try {
                operation.run();
                fail();
            } catch (LipException e) {
                assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
            }
        }
        assertTrue(provider.calls.isEmpty());
    }
}
