package org.levimc.lip.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.LipException;
import org.levimc.lip.host.CommandRunner;
import org.levimc.lip.host.ConfigProvider;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.MemoryConfig;
import org.levimc.lip.host.TestEnvironment;

/** What the configuration of the host does to an operation (lip-sdk(3), "Configuration of an operation"). */
public class EngineConfigTest {
    private static final OperationOptions CHANGE = new OperationOptions(false, false, false);

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private final List<String> hosts = new CopyOnWriteArrayList<>();
    private final List<String> commands = new CopyOnWriteArrayList<>();
    private final OkHttpClient refusing = new OkHttpClient.Builder().addInterceptor(chain -> {
        hosts.add(chain.request().url().host());
        return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1).code(404).message("Not Found")
                .body(ResponseBody.create(new byte[0], null)).build();
    }).build();
    private final CommandRunner runner = (directory, command, env, output, cancel) -> {
        commands.add(command);
        return 0;
    };

    private Engine open(File ws, String side, String githubProxy, String timeZone, ConfigProvider provider) throws Exception {
        Host host = new Host(null, runner, null, null, null, null, provider,
                new TestEnvironment(timeZone, Collections.<String>emptyList()).cache(tmp.newFolder()).transport(refusing));
        return EngineFactory.open(ws, new EngineOptions(side, "win-x64", githubProxy, false), host);
    }

    private static String text(JsonObject o, String key) {
        return o.get(key).isJsonNull() ? null : o.get(key).getAsString();
    }

    // REQ-CFG-005, INV-SDK-001: the proxy of the GitHub requests of an operation, of the shared cases.
    @Test
    public void githubProxyOfTheSharedCases() throws Exception {
        int count = 0;
        for (JsonElement element : Conformance.json("config/cases.json").getAsJsonObject().getAsJsonArray("githubProxy")) {
            JsonObject c = element.getAsJsonObject();
            count++;
            MemoryConfig provider = c.get("provider").getAsBoolean() ? new MemoryConfig() : null;
            if (text(c, "stored") != null) provider.user.put("github_proxy", text(c, "stored"));
            hosts.clear();
            Engine engine = open(tmp.newFolder(), "client", text(c, "option"), text(c, "timeZone"), provider);
            try {
                engine.plan(Collections.singletonList("github.com/example/proxied@1.0.0"), false, new Cancel());
                fail(text(c, "description"));
            } catch (LipException e) {
                assertFalse(text(c, "description"), hosts.isEmpty());
                assertEquals(text(c, "description"), text(c, "host"), hosts.get(0));
            }
        }
        assertTrue(count >= 9);
    }

    // REQ-CFG-005: an open engine reads the configuration for each operation.
    @Test
    public void githubProxyChangesBetweenOperations() throws Exception {
        MemoryConfig provider = new MemoryConfig();
        Engine engine = open(tmp.newFolder(), "client", null, "UTC", provider);
        for (String proxy : Arrays.asList("first.example", "second.example", "third.example")) {
            provider.user.put("github_proxy", "https://" + proxy + "/");
            hosts.clear();
            try {
                engine.install(Collections.singletonList("github.com/example/changed@1.0.0"),
                        new OperationOptions(true, false, false), new Cancel());
                fail(proxy);
            } catch (LipException e) {
                assertEquals(proxy, hosts.get(0));
            }
        }
    }

    private String hookPackage() throws IOException {
        File src = tmp.newFolder();
        Files.write(new File(src, "lip.toml").toPath(), ("format = 4\nid = \"example.com/hooked\"\nversion = \"1.0.0\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + "hooks = { post_install = [\"installed\"], pre_uninstall = [\"removed\"] }\n"
                + "[[variants.\"\".assets]]\ntype = \"self\"\nplace = [{src = \"data\", dest = \"data\"}]\n")
                .getBytes(StandardCharsets.UTF_8));
        Files.write(new File(src, "data").toPath(), new byte[] {1});
        return src.getPath();
    }

    // REQ-CFG-006: run_hooks = false runs no hook command, for each operation anew.
    @Test
    public void runHooksTurnedOff() throws Exception {
        File ws = tmp.newFolder();
        List<String> source = Collections.singletonList(hookPackage());
        MemoryConfig provider = new MemoryConfig();
        provider.user.put("run_hooks", "false");
        Engine engine = open(ws, "server", null, "UTC", provider);
        engine.install(source, CHANGE, new Cancel());
        assertTrue(new File(ws, "data").isFile());
        engine.uninstall(Collections.singletonList("example.com/hooked"), CHANGE, new Cancel());
        assertEquals(Collections.<String>emptyList(), commands);
        provider.user.put("run_hooks", "true");
        engine.install(source, CHANGE, new Cancel());
        assertEquals(Collections.singletonList("installed"), commands);
    }

    private interface Operation {
        void run() throws LipException;
    }

    private void failsWith(LipException failure, Operation... operations) {
        for (int i = 0; i < operations.length; i++) {
            try {
                operations[i].run();
                fail("operation " + i);
            } catch (LipException e) {
                assertSame("operation " + i, failure, e);
            }
        }
    }

    // REQ-CFG-007: an operation whose configuration cannot be read changes nothing.
    @Test
    public void unreadableConfigurationChangesNothing() throws Exception {
        File ws = tmp.newFolder();
        List<String> source = Collections.singletonList(hookPackage());
        MemoryConfig provider = new MemoryConfig();
        provider.failure = new LipException("ERR_HOST_CONFIG", "no settings");
        Engine engine = open(ws, "server", null, "UTC", provider);
        SetupRequest setup = new SetupRequest(null, "", false, null, null);
        failsWith(provider.failure,
                () -> engine.plan(source, false, new Cancel()),
                () -> engine.planSetup(setup, new Cancel()),
                () -> engine.install(source, CHANGE, new Cancel()),
                () -> engine.update(Collections.<String>emptyList(), CHANGE, new Cancel()),
                () -> engine.uninstall(Collections.singletonList("example.com/hooked"), CHANGE, new Cancel()),
                () -> engine.setup(setup, CHANGE, new Cancel()));
        assertArrayEquals(new String[0], ws.list());
        assertTrue(commands.isEmpty());
        assertTrue(hosts.isEmpty());
        // Other operations read no configuration.
        provider.calls.clear();
        assertTrue(engine.packages(new Cancel()).isEmpty());
        assertTrue(provider.calls.isEmpty());
    }
}
