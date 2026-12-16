package org.levimc.lip.host;

/**
 * The host of the SDK (lip-sdk(3), "host"): the implementations of the host interfaces that an operation uses, given
 * to the SDK as one value, such as when an engine is opened. Each member may be null when the operations it is given
 * to need none of it; {@link #confirmer} is then {@link Confirmer#UNATTENDED} and {@link #reporter}
 * {@link Reporter#NONE}.
 *
 * <p>Its static members say what the application that embeds the SDK calls itself: the name appears in the messages
 * of the other packages that a user reads ("This build of lip has no CurseForge API key", "lip manages client
 * workspaces only").
 */
public final class Host {
    /** The application name of the messages when {@link #setAppName} was not called. */
    public static final String DEFAULT_APP_NAME = "lip";

    private static volatile String appName = "";

    private final GameProvider gameProvider;
    private final CommandRunner commandRunner;
    private final Reporter reporter;
    private final Confirmer confirmer;
    private final Environment environment;

    /**
     * A host of these implementations; a null reporter or confirmer is {@link Reporter#NONE} or
     * {@link Confirmer#UNATTENDED}.
     */
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter, Confirmer confirmer,
            Environment environment) {
        this.gameProvider = gameProvider;
        this.commandRunner = commandRunner;
        this.reporter = reporter == null ? Reporter.NONE : reporter;
        this.confirmer = confirmer == null ? Confirmer.UNATTENDED : confirmer;
        this.environment = environment;
    }

    /** The game of the workspaces; null when the operations install no game. */
    public GameProvider gameProvider() {
        return gameProvider;
    }

    /** Runs the hook commands; null when the operations run none. */
    public CommandRunner commandRunner() {
        return commandRunner;
    }

    /** Messages for people, and progress. */
    public Reporter reporter() {
        return reporter;
    }

    /** What the user lets the operations do. */
    public Confirmer confirmer() {
        return confirmer;
    }

    /** What the SDK knows of the system. */
    public Environment environment() {
        return environment;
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
