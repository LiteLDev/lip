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
        LOCAL_NOT_A_PACKAGE;
    }

    /**
     * A failure of the role variants ({@link PackageEngine#legacyRoleVariants}; prot/lip-workspace.7.scd, "Role
     * variants") that an application can act on, as the Go and C# engines tell them.
     */
    public enum RoleFailure {
        /**
         * A request of a role variant ("X#client", "X#client_<y>") whose every release looked at is read from a
         * package file without that variant: request "X" ("X#<y>") instead. Kind {@code NO_ENTRY_FOR_ENVIRONMENT}.
         */
        CLIENT_VARIANT_NOT_IN_PACKAGE_FILE,
        /**
         * A request of a role variant whose every release looked at is read from a tooth.json without that label.
         * Kind {@code NO_ENTRY_FOR_ENVIRONMENT}.
         */
        CLIENT_VARIANT_NOT_IN_TOOTH_JSON,
        /**
         * A request "X" ("X#<y>") over an installed "X" read from a package file, whose candidate is read from a
         * tooth.json that keeps its client build in "X#client" ("X#client_<y>"), which is to be requested instead.
         * Kind {@code INVALID_ARGUMENT}.
         */
        CLIENT_BUILD_IN_ROLE_VARIANT,
        /**
         * No set of packages was found because a tooth.json "X#client" and a package file's "X", two builds of one
         * package, cannot both be installed (rule 2). Kind {@code UNSATISFIABLE}.
         */
        ROLE_BUILD_CLASH;
    }

    public final Kind kind;

    public final String argument;

    /** The failure of the role variants that this is, or null. */
    public final RoleFailure roleFailure;

    /**
     * The {@code ERR_*} code of a kind (prot/lip-sdk.3.scd, "Errors"): NO_PACKAGE_FOUND, NO_ENTRY_FOR_ENVIRONMENT and
     * UNSATISFIABLE {@code ERR_PKG_UNRESOLVED}; VERSION_NOT_FOUND {@code ERR_PKG_VERSION_NOT_FOUND};
     * GAME_VERSION_UNSUPPORTED {@code ERR_PKG_GAME_VERSION_UNSUPPORTED}; ALREADY_EXPLICITLY_INSTALLED
     * {@code ERR_PKG_ALREADY_INSTALLED}; NOT_INSTALLED and NOT_EXPLICIT {@code ERR_PKG_NOT_INSTALLED}; CONFLICT
     * {@code ERR_PKG_FILE_CONFLICT}; INVALID_ARGUMENT {@code ERR_PKG_INVALID_ARGUMENT}; INVALID_PACKAGE
     * {@code ERR_PKG_INVALID_PACKAGE}; INVALID_WORKSPACE and ENV_MISMATCH {@code ERR_PKG_INVALID_STATE};
     * WORKSPACE_LOCKED {@code ERR_PKG_WORKSPACE_LOCKED}; NETWORK {@code ERR_PKG_DOWNLOAD_FAILED}; HOOK_FAILED
     * {@code ERR_PKG_HOOK_FAILED}; RECOVERY_FAILED {@code ERR_PKG_INTERRUPTED}; CANCELLED and TIMEOUT
     * {@code ERR_PKG_TASK_CANCELLED}; LOCAL_NOT_FOUND {@code ERR_PKG_LOCAL_NOT_FOUND}; LOCAL_NOT_A_PACKAGE
     * {@code ERR_PKG_LOCAL_NOT_A_PACKAGE}; IO {@code ERR_PKG_OPERATION_FAILED}.
     */
    public static String code(Kind kind) { throw new UnsupportedOperationException(); }
}
