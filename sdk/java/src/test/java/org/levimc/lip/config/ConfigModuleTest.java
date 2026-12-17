package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.io.File;
import java.net.URI;
import java.util.Arrays;
import java.util.Collections;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;
import org.levimc.lip.internal.GithubProxyCore;

/** The operations of the module config (lip-sdk(3), "config"). */
public class ConfigModuleTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private Host host(String timeZone) throws Exception {
        TestEnvironment env = new TestEnvironment(timeZone, Collections.<String>emptyList())
                .dirs(tmp.newFolder(), tmp.newFolder());
        return new Host(null, null, null, null, env);
    }

    @Test
    public void opensTheConfigurationOfTheHostAndItsRegion() throws Exception {
        Host host = host("Asia/Shanghai");
        ConfigStore store = Config.open(host, tmp.newFolder("ws"));
        store.set(Scope.USER, Config.LANGUAGE, "zh-Hans", null);
        assertEquals("zh-Hans", store.get(Scope.USER, Config.LANGUAGE, null));
        assertTrue(new File(host.environment().configDir(), ConfigStore.FILE_NAME).isFile());
        assertEquals(GithubProxyCore.AUTOMATIC, store.effectiveGithubProxy());
        assertEquals("", Config.open(host("Europe/Berlin"), null).effectiveGithubProxy());
        store.delete(Scope.USER, Config.LANGUAGE, null);
        assertNull(store.get(Scope.USER, Config.LANGUAGE, null));
        assertEquals(Arrays.asList("language", "run_hooks", "restart", "github_proxy"),
                Arrays.asList(Config.LANGUAGE, Config.RUN_HOOKS, Config.RESTART, Config.GITHUB_PROXY));
    }

    @Test
    public void aCancelledOperationChangesNothing() throws Exception {
        ConfigStore store = Config.open(host("UTC"), null);
        Cancel cancel = new Cancel();
        cancel.cancel();
        try {
            store.set(Scope.USER, Config.LANGUAGE, "en", cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
        assertNull(store.get(Scope.USER, Config.LANGUAGE, null));
        try {
            Config.probe("", host("UTC"), cancel);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
        }
    }

    @Test
    public void theGithubProxyOperations() throws Exception {
        assertEquals(GithubProxyCore.DEFAULT, Config.normalizeGithubProxy(" "));
        try {
            Config.normalizeGithubProxy("ftp://x");
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_INVALID_GITHUB_PROXY", e.code());
        }
        assertTrue(Config.isValidGithubProxy(""));
        assertFalse(Config.isValidGithubProxy("not a url"));
        assertEquals(GithubProxyCore.AUTOMATIC, Config.effectiveGithubProxy(null, false, true));
        assertEquals("", Config.effectiveGithubProxy(null, false, false));
        assertEquals("", Config.effectiveGithubProxy("", true, true));
        assertEquals(URI.create("https://p.test/https://github.com/o/r.git"),
                Config.rewrite("https://p.test", URI.create("https://github.com/o/r.git")));
        assertTrue(Config.isMainlandChina("Asia/Shanghai", Collections.<String>emptyList()));
    }

    @Test
    public void theProxyOfTheEnvironmentVariablesOfTheHost() {
        TestEnvironment env = new TestEnvironment("UTC", Collections.<String>emptyList())
                .env(Collections.singletonMap("https_proxy", "http://127.0.0.1:7890"));
        assertEquals(URI.create("http://127.0.0.1:7890"), Config.proxyFromEnvironment(URI.create("https://github.com/"), env));
        assertNull(Config.proxyFromEnvironment(URI.create("https://github.com/"),
                new TestEnvironment("UTC", Collections.<String>emptyList())));
    }
}
