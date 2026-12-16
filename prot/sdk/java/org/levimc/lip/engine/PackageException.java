// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import org.levimc.lip.LipException;

/**
 * The one failure type of the package engine. {@link #kind} classifies the failure for the UI, {@link #code()} is its
 * {@code ERR_*} code (prot/lip-sdk.3.scd, "Errors"), {@link #argument} names the source or identity it concerns (or
 * null), and the message is an English detail for the log.
 */
public final class PackageException extends LipException {
    private PackageException() { super(null, null); throw new UnsupportedOperationException(); }

    public enum Kind {
        /** No archive of a source is a package (or none can be obtained). */
        NO_PACKAGE_FOUND,
        /** A package has no such version, or no versions (a LiteLDev package that the catalogue has no file for). */
        VERSION_NOT_FOUND,
        /** A source names packages, but none has an entry for the environment. */
        NO_ENTRY_FOR_ENVIRONMENT,
        /** The game of the workspace does not satisfy a dependency on it, and no host can install another. */
        GAME_VERSION_UNSUPPORTED,
        ALREADY_EXPLICITLY_INSTALLED,
        NOT_INSTALLED,
        NOT_EXPLICIT,
        /** No valid set of packages satisfies the requests (workspace 3). */
        UNSATISFIABLE,
        /** A file owned by another package, a duplicate identity or mod name. */
        CONFLICT,
        INVALID_ARGUMENT,
        INVALID_PACKAGE,
        INVALID_WORKSPACE,
        /** The state file records another environment. */
        ENV_MISMATCH,
        WORKSPACE_LOCKED,
        NETWORK,
        HOOK_FAILED,
        IO,
        RECOVERY_FAILED,
        CANCELLED,
        TIMEOUT;
    }

    public final Kind kind;

    public final String argument;

    /**
     * The {@code ERR_*} code of a kind: NO_PACKAGE_FOUND {@code ERR_PKG_NOT_FOUND}, VERSION_NOT_FOUND
     * {@code ERR_PKG_VERSION_NOT_FOUND}, GAME_VERSION_UNSUPPORTED {@code ERR_PKG_GAME_VERSION_UNSUPPORTED}, CANCELLED and
     * TIMEOUT {@code ERR_PKG_TASK_CANCELLED}; any other {@code ERR_PKG_} followed by the name of the kind.
     */
    public static String code(Kind kind) { throw new UnsupportedOperationException(); }
}
