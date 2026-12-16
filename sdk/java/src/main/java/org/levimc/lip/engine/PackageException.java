package org.levimc.lip.engine;

import org.levimc.lip.LipException;

/**
 * The one failure type of the package engine. {@link #kind} classifies the failure for the UI, {@link #code()} is its
 * {@code ERR_*} code (prot/lip-sdk.3.scd, "Errors"), {@link #argument} names the source or identity it concerns (or
 * null), and the message is an English detail for the log.
 */
public final class PackageException extends LipException {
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
        TIMEOUT,
    }

    public final Kind kind;
    public final String argument;

    public PackageException(Kind kind, String message) {
        this(kind, null, message, null);
    }

    public PackageException(Kind kind, String argument, String message) {
        this(kind, argument, message, null);
    }

    public PackageException(Kind kind, String argument, String message, Throwable cause) {
        super(code(kind), message, cause);
        this.kind = kind;
        this.argument = argument;
    }

    /**
     * The {@code ERR_*} code of a kind: the code of the table that means it, else {@code ERR_PKG_} followed by the
     * name of the kind.
     */
    public static String code(Kind kind) {
        switch (kind) {
            case NO_PACKAGE_FOUND: return "ERR_PKG_NOT_FOUND";
            case VERSION_NOT_FOUND: return "ERR_PKG_VERSION_NOT_FOUND";
            case GAME_VERSION_UNSUPPORTED: return "ERR_PKG_GAME_VERSION_UNSUPPORTED";
            case CANCELLED:
            case TIMEOUT: return "ERR_PKG_TASK_CANCELLED";
            default: return "ERR_PKG_" + kind.name();
        }
    }

    /** The same failure, now naming {@code argument} (kept when this one already names one). */
    public PackageException withArgument(String argument) {
        if (this.argument != null) return this;
        PackageException e = new PackageException(kind, argument, getMessage(), getCause());
        e.setStackTrace(getStackTrace());
        return e;
    }
}
