// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

/**
 * The interfaces of the host (lip-sdk(3), "host": {@code Host { gameProvider, commandRunner, reporter, confirmer,
 * environment }}), given to the SDK when it opens a module, such as {@code engine.EngineFactory.open}. Its static
 * members say what the application that embeds the SDK says about itself: its name appears in the messages of the
 * other packages that a user reads ("This build of lip has no CurseForge API key", "lip manages client workspaces
 * only").
 */
public final class Host {
    /**
     * The interfaces of a host. {@code gameProvider} and {@code commandRunner} may be null: the host then provides no
     * game and runs no hook command; a null {@code reporter} is {@link Reporter#NONE} and a null {@code confirmer}
     * {@link Confirmer#UNATTENDED}. {@code environment} is required.
     */
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter, Confirmer confirmer, Environment environment) { throw new UnsupportedOperationException(); }

    /** The game of a workspace; null when the host provides none. */
    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    /** What runs hook commands; null when the host runs none. */
    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    /** Where messages and progress go. */
    public Reporter reporter() { throw new UnsupportedOperationException(); }

    /** Who confirms hook commands and a new game. */
    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    /** What the host tells the SDK about the system. */
    public Environment environment() { throw new UnsupportedOperationException(); }

    /** The application name of the messages when {@link #setAppName} was not called. */
    public static final String DEFAULT_APP_NAME = "lip";

    /**
     * Sets the application name the messages of the SDK use, such as "LeviLauncher"; null or "" (after trimming)
     * restores {@link #DEFAULT_APP_NAME}. Call it once at start-up, before the SDK reports anything.
     */
    public static void setAppName(String name) { throw new UnsupportedOperationException(); }

    /** The application name the messages of the SDK use. */
    public static String appName() { throw new UnsupportedOperationException(); }
}
