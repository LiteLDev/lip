package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertThrows;

import okhttp3.OkHttpClient;
import org.junit.Test;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/** The data types of a host (lip-sdk(3), "Host") and the unattended confirmer. */
public class HostTest {
    private final OkHttpClient transport = new OkHttpClient();
    private final Environment env = new Environment("app", "app/1.0", new File("cache"), transport);

    @Test
    public void aHostKeepsWhatItIsGiven() {
        Profile profile = new Profile("server", "win-x64");
        CommandRunner runner = (dir, command, env, output, cancel) -> 0;
        Config config = new Config("", true);
        Host host = new Host(env, profile, config, null, runner, null, Confirmer.UNATTENDED, null, null);
        assertSame(env, host.environment());
        assertSame(profile, host.profile());
        assertSame(config, host.config());
        assertSame(runner, host.commandRunner());
        assertSame(Confirmer.UNATTENDED, host.confirmer());
        assertNull(host.gameProvider());
        assertNull(host.reporter());
        assertNull(host.assetHandler());
        assertNull(host.sourceProvider());
        Host bare = new Host(env, profile);
        assertSame(env, bare.environment());
        assertSame(profile, bare.profile());
        assertNull(bare.config());
        assertNull(bare.commandRunner());
        assertNull(bare.confirmer());
    }

    @Test
    public void theDataTypesAreValues() {
        assertEquals("app", env.appName());
        assertEquals("app/1.0", env.userAgent());
        assertEquals(new File("cache"), env.cacheDir());
        assertSame(transport, env.transport());
        assertEquals(env, new Environment("app", "app/1.0", new File("cache"), transport));
        assertNotEquals(env, new Environment("app", "app/1.0", new File("other"), transport));

        Config config = new Config("https://proxy.example/", true);
        assertEquals("https://proxy.example/", config.githubProxy());
        assertEquals(true, config.ignoreScripts());
        assertEquals(config, new Config("https://proxy.example/", true));
        assertEquals(config.hashCode(), new Config("https://proxy.example/", true).hashCode());
        assertNotEquals(config, new Config("https://proxy.example/", false));
        assertEquals("", new Config(null, false).githubProxy());

        List<String> dirs = new ArrayList<>(Arrays.asList("mods", "/worlds/", null, "mods/"));
        Profile profile = new Profile("client", "android-arm64", true, dirs, true);
        dirs.clear();
        assertEquals("client", profile.side());
        assertEquals("android-arm64", profile.platform());
        assertEquals(true, profile.legacyRoleVariants());
        assertEquals(true, profile.concurrent());
        assertEquals(Arrays.asList("mods", "worlds"), profile.protectedDirs());
        assertThrows(UnsupportedOperationException.class, () -> profile.protectedDirs().add("x"));
        Profile bare = new Profile("client", "android-arm64");
        assertEquals(false, bare.legacyRoleVariants());
        assertEquals(false, bare.concurrent());
        assertEquals(Collections.emptyList(), bare.protectedDirs());
        assertEquals(bare, new Profile("client", "android-arm64", false, null, false));
        assertNotEquals(bare, profile);
    }

    @Test
    public void theConfirmerWithoutAUserRunsHooksButInstallsNoGame() throws Exception {
        assertEquals(true, Confirmer.UNATTENDED.confirmHooks(Collections.<HookConfirmation>emptyList(), null));
        assertEquals(false, Confirmer.UNATTENDED.confirmGame(null, Lip.parseGameVersion("1.21.130"), null));
        StringBuilder units = new StringBuilder();
        for (ProgressUnit u : ProgressUnit.values()) units.append(u.name().toLowerCase(Locale.ROOT)).append(' ');
        assertEquals("packages objects blobs bytes files commands ", units.toString());
        assertEquals("git_fetch", ProgressStage.GIT_FETCH.name().toLowerCase(Locale.ROOT));
    }
}
