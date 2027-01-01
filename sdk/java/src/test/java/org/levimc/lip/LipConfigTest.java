package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.levimc.lip.internal.engine.TestGame;
import org.levimc.lip.internal.engine.TestReporter;

import java.io.File;
import java.io.IOException;
import java.net.URI;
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

/** What the {@link Config} of a host does to a {@link Lip} (lip-sdk(3), "Host"). */
public class LipConfigTest {
    private static final OperationOptions CHANGE = new OperationOptions(false, false, false);

    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    /** The hosts of the URLs of the requests, other than those of the list of game builds. */
    private final List<String> hosts = new CopyOnWriteArrayList<>();
    private final List<String> commands = new CopyOnWriteArrayList<>();
    private final List<String> messages = new CopyOnWriteArrayList<>();
    private final List<String> asked = new CopyOnWriteArrayList<>();
    private final OkHttpClient transport = new OkHttpClient.Builder().addInterceptor(chain -> {
        boolean builds = chain.request().url().host().equals("levimc.org");
        if (!builds) hosts.add(chain.request().url().host());
        byte[] body = builds ? "{\"server/win-x64\": [\"1.21.140.2\"]}".getBytes(StandardCharsets.UTF_8) : new byte[0];
        return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1).code(builds ? 200 : 404)
                .message("").body(ResponseBody.create(body, null)).build();
    }).build();
    private final CommandRunner runner = (directory, command, env, output, cancel) -> {
        commands.add(command);
        return 0;
    };
    private final Confirmer confirmer = new Confirmer() {
        @Override public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) {
            for (HookConfirmation p : packages) asked.add(p.identity());
            return true;
        }
        @Override public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) { return true; }
    };

    private Lip lip(Config config) throws Exception {
        return new Lip(new Host(new Environment("test", "test", tmp.newFolder(), transport), new Profile("server", "win-x64"),
                config, TestGame.installable(null), runner, TestReporter.to(messages), confirmer, null, null));
    }

    private static Config config(JsonObject c) {
        if (c.get("config").isJsonNull()) return null;
        JsonObject o = c.getAsJsonObject("config");
        return new Config(o.get("githubProxy").getAsString(), o.get("ignoreScripts").getAsBoolean());
    }

    private static List<JsonObject> cases(String name) {
        List<JsonObject> out = new CopyOnWriteArrayList<>();
        for (JsonElement e : Conformance.json("config/cases.json").getAsJsonObject().getAsJsonArray(name)) out.add(e.getAsJsonObject());
        return out;
    }

    // REQ-CFG-005, REQ-CFG-008, INV-SDK-001: the proxy of the GitHub requests of a Lip, of the shared cases.
    @Test
    public void githubProxyOfTheSharedCases() throws Exception {
        int count = 0;
        for (JsonObject c : cases("githubProxy")) {
            String what = c.get("description").getAsString();
            count++;
            hosts.clear();
            Lip lip;
            try {
                lip = lip(config(c));
            } catch (LipException e) {
                assertTrue(what + ": " + e, c.has("error"));
                assertEquals(what, c.get("error").getAsString(), e.code());
                assertTrue(what, hosts.isEmpty());
                continue;
            }
            assertFalse(what, c.has("error"));
            try {
                lip.plan(tmp.newFolder(), Collections.singletonList("github.com/example/proxied@1.0.0"), false, new Cancel());
                fail(what);
            } catch (LipException e) {
                assertFalse(what, hosts.isEmpty());
                assertEquals(what, c.get("host").getAsString(), hosts.get(0));
            }
            hosts.clear();
            try {
                lip.listRefs(URI.create("https://github.com/example/proxied.git"), Collections.singletonList("refs/tags/"), new Cancel());
                fail(what);
            } catch (LipException e) {
                assertFalse(what, hosts.isEmpty());
                assertEquals(what, c.get("host").getAsString(), hosts.get(0));
            }
        }
        assertTrue(count >= 6);
    }

    private interface Operation {
        void run() throws LipException;
    }

    // REQ-CFG-005: every operation that requests a package of GitHub, and a null proxy, which is direct.
    @Test
    public void githubProxyOfEachOperation() throws Exception {
        List<String> requests = Collections.singletonList("github.com/example/proxied@1.0.0");
        SetupRequest setup = new SetupRequest(null, "", false, null, requests);
        for (String proxy : Arrays.asList("https://proxy.example/", null)) {
            String host = proxy == null ? "github.com" : "proxy.example";
            Lip lip = lip(new Config(proxy, false));
            File ws = tmp.newFolder();
            Operation[] operations = {
                    () -> lip.plan(ws, requests, false, new Cancel()),
                    () -> lip.install(ws, requests, CHANGE, new Cancel()),
                    () -> lip.planSetup(ws, setup, new Cancel()),
                    () -> lip.setup(ws, setup, CHANGE, new Cancel())};
            for (int i = 0; i < operations.length; i++) {
                hosts.clear();
                try {
                    operations[i].run();
                    fail("operation " + i);
                } catch (LipException e) {
                    assertFalse("operation " + i + ": " + e, hosts.isEmpty());
                    assertEquals("operation " + i, host, hosts.get(0));
                }
            }
        }
    }

    private File hookPackage(File dir, String version) throws IOException {
        Files.write(new File(dir, "lip.toml").toPath(), ("format = 4\nid = \"example.com/hooked\"\nversion = \"" + version + "\"\n"
                + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
                + "hooks = { post_install = [\"installed " + version + "\"], pre_uninstall = [\"removed " + version + "\"] }\n"
                + "[[variants.\"\".assets]]\ntype = \"self\"\nplace = [{src = \"data\", dest = \"data\"}]\n")
                .getBytes(StandardCharsets.UTF_8));
        Files.write(new File(dir, "data").toPath(), version.getBytes(StandardCharsets.UTF_8));
        return dir;
    }

    // REQ-CFG-006, INV-SDK-001: whether the hook commands of an installation run, of the shared cases.
    @Test
    public void ignoreScriptsOfTheSharedCases() throws Exception {
        List<String> source = Collections.singletonList(hookPackage(tmp.newFolder(), "1.0.0").getPath());
        int count = 0;
        for (JsonObject c : cases("ignoreScripts")) {
            String what = c.get("description").getAsString();
            count++;
            commands.clear();
            File ws = tmp.newFolder();
            lip(config(c)).install(ws, source, new OperationOptions(false, c.get("option").getAsBoolean(), false),
                    new Cancel());
            assertTrue(what, new File(ws, "data").isFile());
            assertEquals(what, c.get("run").getAsBoolean() ? Collections.singletonList("installed 1.0.0")
                    : Collections.<String>emptyList(), commands);
        }
        assertTrue(count >= 4);
    }

    // REQ-CFG-006: each operation that runs hook commands, and the plans, which name them.
    @Test
    public void ignoreScriptsOfEachOperation() throws Exception {
        for (boolean ignore : new boolean[] {true, false}) {
            commands.clear();
            asked.clear();
            messages.clear();
            File ws = tmp.newFolder(), dir = hookPackage(tmp.newFolder(), "1.0.0");
            List<String> source = Collections.singletonList(dir.getPath()), id = Collections.singletonList("example.com/hooked");
            Lip lip = lip(new Config("", ignore));
            SetupRequest setup = new SetupRequest(null, "", false, null, source);

            lip.plan(ws, source, false, new Cancel());
            assertEquals(!ignore, String.join("\n", messages).contains("installed 1.0.0"));
            messages.clear();
            lip.planSetup(ws, setup, new Cancel());
            assertEquals(!ignore, String.join("\n", messages).contains("installed 1.0.0"));
            assertTrue(asked.isEmpty());

            lip.install(ws, source, CHANGE, new Cancel());
            hookPackage(dir, "2.0.0");
            lip.update(ws, source, CHANGE, new Cancel());
            assertEquals("2.0.0", new String(Files.readAllBytes(new File(ws, "data").toPath()), StandardCharsets.UTF_8));
            lip.uninstall(ws, id, CHANGE, new Cancel());
            assertFalse(new File(ws, "data").exists());
            lip.setup(ws, setup, CHANGE, new Cancel());
            assertTrue(new File(ws, "data").isFile());

            assertEquals(ignore ? Collections.<String>emptyList()
                    : Arrays.asList("installed 1.0.0", "removed 1.0.0", "installed 2.0.0", "removed 2.0.0", "installed 2.0.0"), commands);
            assertEquals(ignore, asked.isEmpty());
        }
    }
}
