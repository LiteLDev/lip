package org.levimc.lip.host;

import static org.junit.Assert.assertEquals;

import org.junit.After;
import org.junit.Test;

public class HostTest {
    @After
    public void restore() {
        Host.setAppName(null);
    }

    @Test
    public void theAppNameIsLipUntilSetAndEmptyRestoresIt() {
        assertEquals(Host.DEFAULT_APP_NAME, Host.appName());
        assertEquals("lip", Host.appName());
        Host.setAppName(" LeviLauncher ");
        assertEquals("LeviLauncher", Host.appName());
        Host.setAppName("");
        assertEquals("lip", Host.appName());
        Host.setAppName("LeviLauncher");
        Host.setAppName(null);
        assertEquals("lip", Host.appName());
    }

    @Test
    public void aHostHoldsItsImplementationsAndDefaultsTheReporterAndTheConfirmer() {
        CommandRunner runner = (dir, command, env, output, cancel) -> 0;
        Host host = new Host(null, runner, null, null, null);
        assertEquals(null, host.gameProvider());
        assertEquals(runner, host.commandRunner());
        assertEquals(Reporter.NONE, host.reporter());
        assertEquals(Confirmer.UNATTENDED, host.confirmer());
        assertEquals(null, host.environment());
    }

    @Test
    public void theConfirmerWithoutAUserRunsHooksButInstallsNoGame() {
        assertEquals(true, Confirmer.UNATTENDED.confirmHooks(java.util.Collections.<HookConfirmation>emptyList()));
        assertEquals(false, Confirmer.UNATTENDED.confirmGame(null, "1.21.130"));
        StringBuilder units = new StringBuilder();
        for (Progress.Unit u : Progress.Unit.values()) units.append(u.value()).append(' ');
        assertEquals("packages objects blobs bytes files commands ", units.toString());
        assertEquals("git_fetch", Progress.Stage.GIT_FETCH.value());
    }
}
