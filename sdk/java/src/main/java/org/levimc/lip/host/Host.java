package org.levimc.lip.host;

/**
 * What the application that embeds the SDK says about itself. Its name appears in the messages of the other packages
 * that a user reads ("This build of lip has no CurseForge API key", "lip manages client workspaces only").
 */
public final class Host {
    /** The application name of the messages when {@link #setAppName} was not called. */
    public static final String DEFAULT_APP_NAME = "lip";

    private static volatile String appName = "";

    private Host() {
    }

    /**
     * Sets the application name the messages of the SDK use, such as "LeviLauncher"; null or "" (after trimming)
     * restores {@link #DEFAULT_APP_NAME}. Call it once at start-up, before the SDK reports anything.
     */
    public static void setAppName(String name) {
        appName = name == null ? "" : name.trim();
    }

    /** The application name the messages of the SDK use. */
    public static String appName() {
        String name = appName;
        return name.isEmpty() ? DEFAULT_APP_NAME : name;
    }
}
