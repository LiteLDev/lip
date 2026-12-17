package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.internal.GithubProxyCore;

/** config.toml(5) and lip-compatibility(7), "liprc.json", with the cases of sdk/go/config. */
public class ConfigStoreTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private final List<ConfigException> ignored = new ArrayList<>();

    private ConfigStore store(File dir) throws Exception {
        return new ConfigStore(dir, tmp.newFolder()).inMainlandChina(() -> false).onIgnored(ignored::add);
    }

    private static void write(File f, String text) throws Exception {
        f.getParentFile().mkdirs();
        Files.write(f.toPath(), text.getBytes(StandardCharsets.UTF_8));
    }

    private static String read(File f) throws Exception {
        return new String(Files.readAllBytes(f.toPath()), StandardCharsets.UTF_8);
    }

    @Test
    public void missingFilesGiveTheDefaults() throws Exception {
        File dir = new File(tmp.getRoot(), "config");
        ConfigStore s = store(dir);
        List<Setting> list = s.list(Scope.USER);
        assertEquals(Arrays.asList("github_proxy", "language", "run_hooks"), ConfigStore.keys(Scope.USER));
        assertNull(list.get(0).value());
        assertNull(list.get(1).value());
        assertEquals("true", list.get(2).value());
        assertEquals(ConfigStore.RESTART_NEVER, s.restart());
        assertTrue(s.runHooks());
        assertNull(s.githubProxy());
        assertEquals("", s.effectiveGithubProxy());
        assertTrue(ignored.isEmpty());
        assertFalse("reading created the config directory", dir.exists());
    }

    @Test
    public void setWritesTheFileWithoutDefaults() throws Exception {
        File dir = new File(tmp.getRoot(), "config");
        ConfigStore s = store(dir);
        s.set(Scope.USER, ConfigStore.GITHUB_PROXY, "https://proxy.example/");
        s.set(Scope.USER, ConfigStore.RUN_HOOKS, "false");
        s.set(Scope.USER, ConfigStore.LANGUAGE, "zh-Hans");
        File path = new File(dir, ConfigStore.FILE_NAME);
        assertEquals("format = 4\ngithub_proxy = \"https://proxy.example/\"\nlanguage = \"zh-Hans\"\nrun_hooks = false\n", read(path));
        assertFalse(s.runHooks());
        assertEquals("zh-Hans", s.language());
        s.set(Scope.USER, ConfigStore.RUN_HOOKS, "true");
        s.delete(Scope.USER, ConfigStore.LANGUAGE);
        assertEquals("format = 4\ngithub_proxy = \"https://proxy.example/\"\n", read(path));
        assertEquals("https://proxy.example/", s.githubProxy());
        assertEquals(1, dir.list().length);
    }

    @Test
    public void emptyGithubProxyIsConfigured() throws Exception {
        File dir = new File(tmp.getRoot(), "config");
        ConfigStore s = store(dir).inMainlandChina(() -> true);
        assertEquals(GithubProxyCore.AUTOMATIC, s.effectiveGithubProxy());
        s.set(Scope.USER, ConfigStore.GITHUB_PROXY, "");
        assertEquals("", s.githubProxy());
        assertEquals("", s.effectiveGithubProxy());
        assertEquals("format = 4\ngithub_proxy = \"\"\n", read(new File(dir, ConfigStore.FILE_NAME)));
    }

    @Test
    public void invalidKeysAndValuesChangeNothing() throws Exception {
        File dir = new File(tmp.getRoot(), "config");
        ConfigStore s = store(dir);
        try {
            s.set(Scope.USER, ConfigStore.RESTART, ConfigStore.RESTART_ON_FAILURE);
            fail();
        } catch (ConfigException e) {
            assertEquals(ConfigException.Kind.KEY, e.kind());
            assertTrue(e.getMessage(), e.getMessage().contains("restart is a key of the workspace configuration"));
        }
        try {
            s.delete(Scope.WORKSPACE, "nope");
            fail();
        } catch (ConfigException e) {
            assertEquals(ConfigException.Kind.KEY, e.kind());
            assertTrue(e.getMessage(), e.getMessage().contains("whose only key is restart"));
        }
        String[][] bad = {{ConfigStore.GITHUB_PROXY, "example.com"}, {ConfigStore.LANGUAGE, "fr"}, {ConfigStore.RUN_HOOKS, "yes"}};
        for (String[] b : bad) {
            try {
                s.set(Scope.USER, b[0], b[1]);
                fail(b[0]);
            } catch (ConfigException e) {
                assertEquals(ConfigException.Kind.VALUE, e.kind());
                assertEquals(b[0], e.key());
            }
        }
        try {
            s.get(Scope.USER, "format");
            fail();
        } catch (ConfigException e) {
            assertEquals(ConfigException.Kind.KEY, e.kind());
        }
        assertFalse("an invalid change wrote a file", dir.exists());
    }

    @Test
    public void invalidFileIsIgnoredAndRewritten() throws Exception {
        for (String text : new String[] {"this is not TOML", "github_proxy = \"https://p.example/\"\n", "format = 3\n",
                "format = 4\nrun_hooks = \"false\"\n", "format = 4\nlanguage = \"fr\"\n",
                "format = 4\ngithub_proxy = \"https://p.example/\"\nlanguage = 1\n", "format = 4\ngithub_proxy = \"not a uri\"\n"}) {
            ignored.clear();
            File dir = tmp.newFolder();
            ConfigStore s = store(dir);
            File path = new File(dir, ConfigStore.FILE_NAME);
            write(path, text);
            List<Setting> list = s.list(Scope.USER);
            assertFalse(text, list.get(0).value() != null || list.get(1).value() != null);
            assertEquals(text, "true", list.get(2).value());
            assertEquals(text, 1, ignored.size());
            assertEquals(ConfigException.Kind.FILE, ignored.get(0).kind());
            assertEquals(path.getPath(), ignored.get(0).path());
            s.set(Scope.USER, ConfigStore.LANGUAGE, "en");
            assertEquals(text, "format = 4\nlanguage = \"en\"\n", read(path));
        }
    }

    @Test
    public void otherKeysAreIgnored() throws Exception {
        File dir = tmp.newFolder();
        ConfigStore s = store(dir);
        write(new File(dir, ConfigStore.FILE_NAME), "format = 4\nrestart = 12\n[x]\ny = 1\n");
        assertNull(s.language());
        assertTrue(ignored.isEmpty());
    }

    @Test
    public void workspaceConfiguration() throws Exception {
        File dir = new File(tmp.getRoot(), "config"), ws = tmp.newFolder("ws");
        ConfigStore s = new ConfigStore(dir, ws);
        s.set(Scope.WORKSPACE, ConfigStore.RESTART, ConfigStore.RESTART_ON_FAILURE);
        File path = new File(ws, ".lip/" + ConfigStore.FILE_NAME);
        assertEquals("format = 4\nrestart = \"on-failure\"\n", read(path));
        assertEquals(ConfigStore.RESTART_ON_FAILURE, s.restart());
        s.set(Scope.WORKSPACE, ConfigStore.RESTART, ConfigStore.RESTART_NEVER);
        assertEquals("format = 4\n", read(path));
        assertFalse("the user configuration was written", dir.exists());
        assertEquals(path, s.path(Scope.WORKSPACE));
        try {
            new ConfigStore(dir, null).restart();
            fail();
        } catch (ConfigException e) {
            assertEquals(ConfigException.Kind.IO, e.kind());
        }
    }

    @Test
    public void liprcIsConverted() throws Exception {
        File dir = tmp.newFolder();
        File liprc = new File(dir, ConfigStore.LIPRC_FILE_NAME), toml = new File(dir, ConfigStore.FILE_NAME);
        write(liprc, "{\"format_version\": 3, \"github_proxy\": \"https://old.example/\", \"cache_dir\": \"x\"}");
        List<File> migrated = new ArrayList<>();
        ConfigStore s = store(dir).onMigrated((from, to) -> {
            migrated.add(from);
            migrated.add(to);
        });
        s.dryRun(true);
        assertEquals("https://old.example/", s.githubProxy());
        assertTrue("a dry run deleted liprc.json", liprc.exists());
        assertFalse("a dry run wrote config.toml", toml.exists());
        s.dryRun(false);
        assertEquals("https://old.example/", s.githubProxy());
        assertFalse(liprc.exists());
        assertEquals("format = 4\ngithub_proxy = \"https://old.example/\"\n", read(toml));
        assertEquals(Arrays.asList(liprc, toml), migrated);
        assertTrue(ignored.isEmpty());
    }

    @Test
    public void liprcWithoutVersionIsConverted() throws Exception {
        File dir = tmp.newFolder();
        write(new File(dir, ConfigStore.LIPRC_FILE_NAME), "{\"github_proxy\": 1}");
        assertNull(store(dir).githubProxy());
        assertEquals("format = 4\n", read(new File(dir, ConfigStore.FILE_NAME)));
    }

    @Test
    public void otherLiprcIsKept() throws Exception {
        for (String text : new String[] {"{\"format_version\": 2, \"github_proxy\": \"https://x/\"}", "[]", "{\"a\": 1,}"}) {
            ignored.clear();
            File dir = tmp.newFolder();
            File liprc = new File(dir, ConfigStore.LIPRC_FILE_NAME);
            write(liprc, text);
            assertNull(text, store(dir).githubProxy());
            assertEquals(text, 1, ignored.size());
            assertEquals(text, read(liprc));
            assertFalse(text, new File(dir, ConfigStore.FILE_NAME).exists());
        }
    }

    @Test
    public void keys() {
        assertEquals("true", ConfigStore.defaultValue(Scope.USER, ConfigStore.RUN_HOOKS));
        assertNull(ConfigStore.defaultValue(Scope.USER, ConfigStore.GITHUB_PROXY));
        assertEquals(ConfigStore.RESTART_NEVER, ConfigStore.defaultValue(Scope.WORKSPACE, ConfigStore.RESTART));
        assertNull(ConfigStore.defaultValue(Scope.USER, ConfigStore.RESTART));
        assertTrue(ConfigStore.isBoolean(Scope.USER, ConfigStore.RUN_HOOKS));
        assertFalse(ConfigStore.isBoolean(Scope.USER, ConfigStore.LANGUAGE));
        assertEquals(Arrays.asList("restart"), ConfigStore.keys(Scope.WORKSPACE));
    }
}
