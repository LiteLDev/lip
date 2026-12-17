package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.toml.TomlFormatException;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;

/**
 * The operations of the module {@code packagefile} (prot/lip-sdk.3.scd, "Modules"): the package file
 * (prot/lip.toml.5.scd) and the state file (prot/state.json.5.scd).
 */
public final class PackageFile {
    private PackageFile() {
    }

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
    public static PackageFileDocument parse(byte[] text) throws LipException {
        try {
            return new PackageFileDocument(PackageFileParser.parseToml(text));
        } catch (IllegalArgumentException e) {
            boolean toml = e instanceof TomlFormatException || e.getCause() instanceof TomlFormatException;
            throw new LipException(toml ? "ERR_TOML_PARSE" : "ERR_PKG_INVALID_PACKAGE", e.getMessage(), e);
        }
    }

    /**
     * The state file of a workspace (prot/state.json.5.scd); null when it has none. Fails with
     * {@code ERR_PKG_INVALID_STATE} when it cannot be read.
     */
    public static StateFile readState(File workspace) throws LipException {
        File file = new File(workspace, STATE_FILE_NAME);
        if (!file.exists()) return null;
        try {
            return StateFile.parse(Files.readAllBytes(file.toPath()));
        } catch (IOException | IllegalArgumentException e) {
            throw new LipException("ERR_PKG_INVALID_STATE", "Cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    /**
     * lip pkg init (prot/lip-pkg.1.scd, "lip pkg init"): writes {@code lip.toml} in a directory with exactly the
     * members {@code format}, {@code id} (of the options), {@code version} "0.1.0" and one entry for the server on
     * win-x64, and returns it. Fails with {@code ERR_PKG_INVALID_ARGUMENT} when the id is not a package id, and with
     * {@code ERR_PKG_OPERATION_FAILED}, writing nothing, when {@code lip.toml} exists or cannot be written.
     */
    public static PackageFileDocument init(File directory, InitOptions options, Cancel cancel) throws LipException {
        check(cancel);
        String reason = PackageFiles.checkId(options.id());
        if (reason != null) {
            throw new LipException("ERR_PKG_INVALID_ARGUMENT", "'" + options.id() + "' is not a package id: " + reason);
        }
        try {
            PackageFiles.init(directory, options.id());
        } catch (PackageFileException | IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
        }
        return new PackageFileDocument(PackageFileParser.parse(PackageFiles.initial(options.id())));
    }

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
    public static PackageFileDocument migrate(File directory, Asker answer, Cancel cancel) throws LipException {
        check(cancel);
        File packageFile = new File(directory, PackageFileParser.FILE_NAME);
        if (!packageFile.exists() && !new File(directory, ToothCompat.FILE_NAME).isFile()) {
            throw new LipException("ERR_PKG_INVALID_PACKAGE", "There is no " + ToothCompat.FILE_NAME + " in "
                    + directory + ". Run 'lip pkg migrate' in the root directory of the package repository.");
        }
        try {
            for (String note : PackageFiles.migrate(directory, answer, cancel)) answer.note(note);
            return parse(Files.readAllBytes(packageFile.toPath()));
        } catch (PackageFileException e) {
            throw new LipException(e.invalidPackage ? "ERR_PKG_INVALID_PACKAGE" : "ERR_PKG_OPERATION_FAILED",
                    e.getMessage(), e);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
        }
    }

    public static Draft draft(byte[] text) throws LipException {
        return new Draft(text);
    }

    /** Fails with {@code ERR_PKG_TASK_CANCELLED} once {@code cancel} fired. */
    static void check(Cancel cancel) throws LipException {
        if (cancel != null) cancel.check();
    }
}
