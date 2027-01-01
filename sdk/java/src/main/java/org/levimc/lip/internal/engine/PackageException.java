package org.levimc.lip.internal.engine;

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
        /** A file owned by another package, a duplicate identity or unsafe path. */
        CONFLICT,
        INVALID_ARGUMENT,
        INVALID_PACKAGE,
        INVALID_WORKSPACE,
        /** The state file records another environment. */
        ENV_MISMATCH,
        WORKSPACE_LOCKED,
        NETWORK,
        HOOK_FAILED,
        /** Asset type not built into Core SDK and not handled by Host.assetHandler (ERR_PKG_UNSUPPORTED_ASSET). */
        UNSUPPORTED_ASSET,
        /** Modpack file is not a modpack with a game dependency (ERR_NOT_A_MODPACK). */
        NOT_A_MODPACK,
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
        CLIENT_VARIANT_NOT_IN_PACKAGE_FILE,
        CLIENT_VARIANT_NOT_IN_TOOTH_JSON,
        CLIENT_BUILD_IN_ROLE_VARIANT,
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

    private PackageException(String explicitCode, Kind kind, String argument, String message, Throwable cause) {
        super(explicitCode, message, cause);
        this.kind = kind;
        this.argument = argument;
        this.roleFailure = null;
    }

    /** Preserves the exact error code thrown by a host interface (protocol/lip-sdk.3.scd, "Errors"). */
    static PackageException fromHost(String context, LipException e) {
        if (e instanceof PackageException) return (PackageException) e;
        if (e.getCause() instanceof PackageException) return (PackageException) e.getCause();
        Kind kind = kindForCode(e.code());
        String msg = e.getMessage() != null && !e.getMessage().isEmpty()
                ? e.getMessage()
                : (context != null ? context : e.code());
        return new PackageException(e.code(), kind, null, msg, e);
    }

    private static Kind kindForCode(String code) {
        if (code == null) return Kind.IO;
        switch (code) {
            case ErrorCodes.ERR_PKG_TASK_CANCELLED: return Kind.CANCELLED;
            case ErrorCodes.ERR_PKG_DOWNLOAD_FAILED: return Kind.NETWORK;
            case ErrorCodes.ERR_PKG_INVALID_PACKAGE: return Kind.INVALID_PACKAGE;
            case ErrorCodes.ERR_PKG_INVALID_ARGUMENT: return Kind.INVALID_ARGUMENT;
            case ErrorCodes.ERR_PKG_FILE_CONFLICT: return Kind.CONFLICT;
            case ErrorCodes.ERR_PKG_HOOK_FAILED: return Kind.HOOK_FAILED;
            case ErrorCodes.ERR_PKG_UNSUPPORTED_ASSET: return Kind.UNSUPPORTED_ASSET;
            case ErrorCodes.ERR_PKG_LOCAL_NOT_FOUND: return Kind.LOCAL_NOT_FOUND;
            case ErrorCodes.ERR_PKG_LOCAL_NOT_A_PACKAGE: return Kind.LOCAL_NOT_A_PACKAGE;
            case ErrorCodes.ERR_NOT_A_MODPACK: return Kind.NOT_A_MODPACK;
            case ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED: return Kind.GAME_VERSION_UNSUPPORTED;
            case ErrorCodes.ERR_PKG_VERSION_NOT_FOUND: return Kind.VERSION_NOT_FOUND;
            default: return Kind.IO;
        }
    }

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
            case UNSUPPORTED_ASSET: return ErrorCodes.ERR_PKG_UNSUPPORTED_ASSET;
            case NOT_A_MODPACK: return ErrorCodes.ERR_NOT_A_MODPACK;
            case RECOVERY_FAILED: return ErrorCodes.ERR_PKG_INTERRUPTED;
            case CANCELLED:
            case TIMEOUT: return ErrorCodes.ERR_PKG_TASK_CANCELLED;
            case LOCAL_NOT_FOUND: return ErrorCodes.ERR_PKG_LOCAL_NOT_FOUND;
            case LOCAL_NOT_A_PACKAGE: return ErrorCodes.ERR_PKG_LOCAL_NOT_A_PACKAGE;
            default: return ErrorCodes.ERR_PKG_OPERATION_FAILED; // IO
        }
    }

    PackageException withRoleFailure(RoleFailure role) {
        PackageException e = new PackageException(kind, argument, getMessage(), getCause(), role);
        e.setStackTrace(getStackTrace());
        return e;
    }

    public PackageException withArgument(String argument) {
        if (this.argument != null) return this;
        PackageException e = new PackageException(code(), kind, argument, getMessage(), getCause());
        e.setStackTrace(getStackTrace());
        return e;
    }
}
