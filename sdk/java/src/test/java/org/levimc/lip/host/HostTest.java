package org.levimc.lip.host;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;

import org.junit.Test;
import org.levimc.lip.internal.HostInternals;

import java.util.Locale;

public class HostTest {
    @Test
    public void aHostHoldsItsImplementationsAndDefaultsTheReporterAndTheConfirmer() {
        CommandRunner runner = (dir, command, env, output, cancel) -> 0;
        Environment env = new TestEnvironment("UTC", java.util.Collections.<String>emptyList());
        Host host = new Host(null, runner, null, null, env);
        assertEquals(null, host.gameProvider());
        assertEquals(runner, host.commandRunner());
        assertNotNull(host.reporter());
        assertEquals(HostInternals.NOOP_REPORTER, host.reporter());
        assertEquals(Confirmer.UNATTENDED, host.confirmer());
        assertEquals(env, host.environment());
        try {
            new Host(null, null, null, null, null);
            org.junit.Assert.fail("a host without an environment");
        } catch (NullPointerException expected) {
            // the environment is required
        }
    }

    @Test
    public void theConfirmerWithoutAUserRunsHooksButInstallsNoGame() throws Exception {
        assertEquals(true, Confirmer.UNATTENDED.confirmHooks(java.util.Collections.<HookConfirmation>emptyList(), null));
        assertEquals(false, Confirmer.UNATTENDED.confirmGame(null, org.levimc.lip.versions.Versions.parseGame("1.21.130"), null));
        StringBuilder units = new StringBuilder();
        for (ProgressUnit u : ProgressUnit.values()) units.append(u.name().toLowerCase(Locale.ROOT)).append(' ');
        assertEquals("packages objects blobs bytes files commands ", units.toString());
        assertEquals("git_fetch", ProgressStage.GIT_FETCH.name().toLowerCase(Locale.ROOT));
    }
}
