package org.levimc.lip.host;

/**
 * The interfaces of the host (lip-sdk(3), "host": {@code Host { gameProvider, commandRunner, reporter, confirmer,
 * environment }}), given to the SDK when it opens a module, such as {@code engine.EngineFactory.open}. Its static
 * members say what the application that embeds the SDK says about itself: its name appears in the messages of the
 * other packages that a user reads ("This build of lip has no CurseForge API key", "lip manages client workspaces
 * only").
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
     * The interfaces of a host. {@code gameProvider} and {@code commandRunner} may be null: the host then provides no
     * game and runs no hook command; a null {@code reporter} is {@link Reporter#NONE} and a null {@code confirmer}
     * {@link Confirmer#UNATTENDED}. {@code environment} is required.
     */
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter, Confirmer confirmer,
                Environment environment) {
        if (environment == null) throw new NullPointerException("environment");
        this.gameProvider = gameProvider;
        this.commandRunner = commandRunner;
        this.reporter = reporter == null ? Reporter.NONE : reporter;
        this.confirmer = confirmer == null ? Confirmer.UNATTENDED : confirmer;
        this.environment = environment;
    }

    /** The game of a workspace; null when the host provides none. */
    public GameProvider gameProvider() {
        return gameProvider;
    }

    /** What runs hook commands; null when the host runs none. */
    public CommandRunner commandRunner() {
        return commandRunner;
    }

    /** Where messages and progress go. */
    public Reporter reporter() {
        return reporter;
    }

    /** Who confirms hook commands and a new game. */
    public Confirmer confirmer() {
        return confirmer;
    }

    /** What the host tells the SDK about the system. */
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
