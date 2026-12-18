package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/**
 * Internal failure type of the package engine.
 */
final class PackageException extends LipException {
    public enum Kind {
        /** No archive of a source is a package (or none can be obtained). */
        NO_PACKAGE_FOUND,
        /** A package has no such version (ERR_PKG_VERSION_NOT_FOUND). */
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
        /** A local path names nothing (ERR_PKG_LOCAL_NOT_FOUND). */
        LOCAL_NOT_FOUND,
        /** A local path names no package (ERR_PKG_LOCAL_NOT_A_PACKAGE). */
        LOCAL_NOT_A_PACKAGE,
    }

    /**
     * A failure of the role variants ({@link Engine#legacyRoleVariants}; lip-workspace(7), "Role variants") that
     * an application can act on, as the Go and C# engines tell them.
     */
    public enum RoleFailure {
        /**
         * A request of a role variant ("X#client", "X#client_<y>") whose every release looked at is read from a
         * package file without that variant: the release keeps its client build in "X" ("X#<y>"), which an
         * application requests instead. Its kind is {@link Kind#NO_ENTRY_FOR_ENVIRONMENT}.
         */
        CLIENT_VARIANT_NOT_IN_PACKAGE_FILE,
        /**
         * A request of a role variant whose every release looked at is read from a tooth.json without that label;
         * their "" may well be a build of the server. Its kind is {@link Kind#NO_ENTRY_FOR_ENVIRONMENT}.
         */
        CLIENT_VARIANT_NOT_IN_TOOTH_JSON,
        /**
         * A request "X" ("X#<y>") over an installed "X" read from a package file, whose candidate is read from a
         * tooth.json that keeps its client build in "X#client" ("X#client_<y>"), which an application requests
         * instead. Its kind is {@link Kind#INVALID_ARGUMENT}.
         */
        CLIENT_BUILD_IN_ROLE_VARIANT,
        /**
         * No set of packages was found because a tooth.json "X#client" and a package file's "X", two builds of one
         * package, cannot both be installed (rule 2): dropping the build that blocked the other lets it be chosen. Its
         * kind is {@link Kind#UNSATISFIABLE}.
         */
        ROLE_BUILD_CLASH,
    }

    public final Kind kind;
    public final String argument;
    /** The failure of the role variants that this is, or null. */
    public final RoleFailure roleFailure;

    public PackageException(Kind kind, String message) {
        this(kind, null, message, null);
    }

    public PackageException(Kind kind, String argument, String message) {
        this(kind, argument, message, null);
    }

    public PackageException(Kind kind, String argument, String message, Throwable cause) {
        this(kind, argument, message, cause, null);
    }

    PackageException(Kind kind, String argument, String message, Throwable cause, RoleFailure roleFailure) {
        super(code(kind, roleFailure), message, cause);
        this.kind = kind;
        this.argument = argument;
        this.roleFailure = roleFailure;
    }

    /**
     * The {@code ERR_*} code of a kind (lip-sdk(3), "Errors"): {@code ERR_PKG_OPERATION_FAILED} for {@link Kind#IO},
     * which no other code names.
     */
    static void checkCancel(Cancel cancel) throws PackageException {
        if (cancel == null || !cancel.isCancelled()) return;
        try {
            cancel.check();
        } catch (LipException e) {
            boolean timedOut = e.getMessage() != null && e.getMessage().contains("timed out");
            throw new PackageException(timedOut ? Kind.TIMEOUT : Kind.CANCELLED, e.getMessage());
        }
    }

    public static String code(Kind kind) {
        return code(kind, null);
    }

    static String code(Kind kind, RoleFailure roleFailure) {
        if (roleFailure != null) {
            switch (roleFailure) {
                case CLIENT_VARIANT_NOT_IN_PACKAGE_FILE: return ErrorCodes.ERR_PKG_CLIENT_VARIANT_IN_TOML;
                case CLIENT_VARIANT_NOT_IN_TOOTH_JSON: return ErrorCodes.ERR_PKG_CLIENT_VARIANT_IN_TOOTH;
                case CLIENT_BUILD_IN_ROLE_VARIANT: return ErrorCodes.ERR_PKG_CLIENT_BUILD_IN_ROLE;
                case ROLE_BUILD_CLASH: return ErrorCodes.ERR_PKG_ROLE_BUILD_CLASH;
            }
        }
        switch (kind) {
            case NO_PACKAGE_FOUND:
            case NO_ENTRY_FOR_ENVIRONMENT:
            case UNSATISFIABLE: return ErrorCodes.ERR_PKG_UNRESOLVED;
            case VERSION_NOT_FOUND: return ErrorCodes.ERR_PKG_VERSION_NOT_FOUND;
            case GAME_VERSION_UNSUPPORTED: return ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED;
            case ALREADY_EXPLICITLY_INSTALLED: return ErrorCodes.ERR_PKG_ALREADY_INSTALLED;
            case NOT_INSTALLED:
            case NOT_EXPLICIT: return ErrorCodes.ERR_PKG_NOT_INSTALLED;
            case CONFLICT: return ErrorCodes.ERR_PKG_FILE_CONFLICT;
            case INVALID_ARGUMENT: return ErrorCodes.ERR_PKG_INVALID_ARGUMENT;
            case INVALID_PACKAGE: return ErrorCodes.ERR_PKG_INVALID_PACKAGE;
            case INVALID_WORKSPACE:
            case ENV_MISMATCH: return ErrorCodes.ERR_PKG_INVALID_STATE;
            case WORKSPACE_LOCKED: return ErrorCodes.ERR_PKG_WORKSPACE_LOCKED;
            case NETWORK: return ErrorCodes.ERR_PKG_DOWNLOAD_FAILED;
            case HOOK_FAILED: return ErrorCodes.ERR_PKG_HOOK_FAILED;
            case RECOVERY_FAILED: return ErrorCodes.ERR_PKG_INTERRUPTED;
            case CANCELLED:
            case TIMEOUT: return ErrorCodes.ERR_PKG_TASK_CANCELLED;
            case LOCAL_NOT_FOUND: return ErrorCodes.ERR_PKG_LOCAL_NOT_FOUND;
            case LOCAL_NOT_A_PACKAGE: return ErrorCodes.ERR_PKG_LOCAL_NOT_A_PACKAGE;
            default: return ErrorCodes.ERR_PKG_OPERATION_FAILED; // IO
        }
    }

    /** The same failure, as the failure {@code role} of the role variants. */
    PackageException withRoleFailure(RoleFailure role) {
        PackageException e = new PackageException(kind, argument, getMessage(), getCause(), role);
        e.setStackTrace(getStackTrace());
        return e;
    }

    /** The same failure, now naming {@code argument} (kept when this one already names one). */
    public PackageException withArgument(String argument) {
        if (this.argument != null) return this;
        PackageException e = new PackageException(kind, argument, getMessage(), getCause(), roleFailure);
        e.setStackTrace(getStackTrace());
        return e;
    }
}
