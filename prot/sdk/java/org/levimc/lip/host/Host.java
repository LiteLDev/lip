// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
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
    /**
     * A host of these implementations; a null reporter or confirmer is {@link Reporter#NONE} or
     * {@link Confirmer#UNATTENDED}.
     */
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter, Confirmer confirmer,
            Environment environment) { throw new UnsupportedOperationException(); }

    /** The game of the workspaces; null when the operations install no game. */
    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    /** Runs the hook commands; null when the operations run none. */
    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    /** Messages for people, and progress. */
    public Reporter reporter() { throw new UnsupportedOperationException(); }

    /** What the user lets the operations do. */
    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    /** What the SDK knows of the system. */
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
