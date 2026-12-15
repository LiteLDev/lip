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
}
