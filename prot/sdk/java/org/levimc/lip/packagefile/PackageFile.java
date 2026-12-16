// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import java.io.File;

/**
 * The operations of the module {@code packagefile} (prot/lip-sdk.3.scd, "Modules"): the package file
 * (prot/lip.toml.5.scd) and the state file (prot/state.json.5.scd).
 */
public final class PackageFile {
    private PackageFile() { throw new UnsupportedOperationException(); }

    /** The state file of a workspace, relative to it (prot/lip-workspace.7.scd, "The .lip directory"). */
    public static final String STATE_FILE_NAME = ".lip/state.json";

    /** The journal of a workspace, relative to it (prot/journal.5.scd). */
    public static final String JOURNAL_FILE_NAME = ".lip/journal";

    /** The file whose lock is the workspace lock, relative to the workspace. */
    public static final String LOCK_FILE_NAME = ".lip/lock";

    /**
     * Reads a {@code lip.toml}: TOML, its templates rendered, validated (prot/lip.toml.5.scd). Fails with
     * {@code ERR_TOML_PARSE} when it is not TOML and {@code ERR_PKG_INVALID_PACKAGE} when it is not a package file.
     */
    public static PackageFileDocument parse(byte[] text) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The state file of a workspace (prot/state.json.5.scd); null when it has none. Fails with
     * {@code ERR_PKG_INVALID_STATE} when it cannot be read.
     */
    public static StateFile readState(File workspace) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * lip pkg init (prot/lip-pkg.1.scd, "lip pkg init"): writes {@code lip.toml} in a directory with exactly the
     * members {@code format}, {@code id} (of the options), {@code version} "0.1.0" and one entry for the server on
     * win-x64, and returns it. Fails with {@code ERR_PKG_INVALID_ARGUMENT} when the id is not a package id, and with
     * {@code ERR_PKG_OPERATION_FAILED}, writing nothing, when {@code lip.toml} exists or cannot be written.
     */
    public static PackageFileDocument init(File directory, InitOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * lip pkg migrate (prot/lip-compatibility.7.scd, "lip pkg migrate"): writes atomically, as {@code lip.toml} in a
     * directory, a package file migrated from the {@code tooth.json} there, deletes {@code tooth.json}, and returns
     * the package file. Values that the result needs are asked of {@code answer} before anything is written, and the
     * notes on what was dropped or converted are told to it. Fails, changing nothing, with
     * {@code ERR_PKG_INVALID_PACKAGE} when {@code tooth.json} is missing or is not one that lip reads, and with
     * {@code ERR_PKG_OPERATION_FAILED} when {@code lip.toml} exists, the user cannot be asked, or a file cannot be
     * written; {@code ERR_PKG_OPERATION_FAILED} too when {@code tooth.json} cannot be deleted after {@code lip.toml}
     * was written.
     */
    public static PackageFileDocument migrate(File directory, Asker answer, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
