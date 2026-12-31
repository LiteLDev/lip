package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import java.net.URI;
import java.util.Arrays;
import java.util.Collections;

import org.junit.Test;
import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;
import org.levimc.lip.internal.GithubProxyCore;

/** The operations of the module config (lip-sdk(3), "config"). */
public class ConfigModuleTest {
    @Test
    public void theKeys() {
        assertEquals(Arrays.asList("language", "run_hooks", "restart", "github_proxy"),
                Arrays.asList(Config.LANGUAGE, Config.RUN_HOOKS, Config.RESTART, Config.GITHUB_PROXY));
    }

    @Test
    public void aCancelledProbeFails() {
        Cancel cancel = new Cancel();
        cancel.cancel();
        try {
            Config.probe("", new Host(null, null, null, null,
                    new TestEnvironment("UTC", Collections.<String>emptyList())), cancel);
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
