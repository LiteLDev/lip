// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.util.List;

/**
 * The state file {@code .lip/state.json} of a workspace (prot/state.json.5.scd), and the names of the other files of
 * {@code .lip} (prot/lip-workspace.7.scd, prot/journal.5.scd). Immutable.
 * <p>
 * {@link #toJson} writes back the members of the file and of its packages that prot/state.json.5.scd does not
 * describe, after the described ones, as they were read.
 */
public final class StateFile {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    /** The directory of a workspace that holds what lip records about it. */
    public static final String LIP_DIRECTORY = ".lip";

    /** The state file, in {@link #LIP_DIRECTORY}. */
    public static final String FILE_NAME = "state.json";

    /** The file that the state file is written to first, then renamed (prot/state.json.5.scd). */
    public static final String STAGED_FILE_NAME = "state.json.tmp";

    /** The file whose lock is the workspace lock (prot/lip-workspace.7.scd). */
    public static final String MUTEX_FILE_NAME = "lock";

    /** The file that a running server of the workspace holds locked (prot/lip-workspace.7.scd). */
    public static final String SERVER_LOCK_FILE_NAME = "server.lock";

    /** The journal of an operation (prot/journal.5.scd). */
    public static final String JOURNAL_FILE_NAME = "journal";

    /** The directory of the saved copies of overridden files, by their SHA-256. */
    public static final String OVERRIDES_DIRECTORY = "overrides";

    /** The directory of the packages installed from local paths. */
    public static final String LOCAL_DIRECTORY = "local";

    /** The state file of lip before v0.40, in the workspace itself (prot/lip-compatibility.7.scd). */
    public static final String TOOTH_LOCK_FILE_NAME = "tooth_lock.json";

    /** The format that the state file records. */
    public static final int FORMAT = 4;

    /** "server" or "client". */
    public final String side;

    /** The platform of the environment, non-empty. */
    public final String platform;

    /** The installed packages, in installation order. */
    public final List<InstalledPackage> packages;

    public StateFile(String side, String platform, List<InstalledPackage> packages) { throw new UnsupportedOperationException(); }

    /** This state file with other packages installed, keeping the members that are not described. */
    public StateFile with(List<InstalledPackage> packages) { throw new UnsupportedOperationException(); }

    /** An installed package (a member of {@code packages}). */
    public static final class InstalledPackage {
        /** Its package file as prot/lip-package.7.scd, "Resolution" read it; every member is kept. */
        public final JsonObject manifest;

        /** {@link #manifest} as {@link PackageFileParser#parse(JsonObject)} reads it. */
        public final PackageDocument document;

        public final String variant;

        public final boolean explicit;

        /** The source of the package; a local path as the file: URI of its absolute path. */
        public final String ref;

        /** 40 lowercase hexadecimal digits; null when it has none. */
        public final String commit;

        /** The files it owns, workspace-relative and '/'-separated. */
        public final List<String> files;

        /** The hooks hash whose hook commands the user let run; null when none. */
        public final String hooksConfirmed;

        /** The files of other packages that it overrode; empty when none. */
        public final List<FileOverride> overrides;

        public InstalledPackage(JsonObject manifest, String variant, boolean explicit, String ref, String commit, List<String> files, String hooksConfirmed, List<FileOverride> overrides) { throw new UnsupportedOperationException(); }

        /** The identity: the id, then '#' and the variant when it is not "". */
        public String identity() { throw new UnsupportedOperationException(); }

        /**
         * This package as an operation that keeps it installed records it: requested explicitly or not, from the
         * source {@code ref}; everything else, the members not described included, is kept.
         */
        public InstalledPackage kept(boolean explicit, String ref) { throw new UnsupportedOperationException(); }
    }

    /** A file of another installed package that a package overrode (a member of {@code overrides}). */
    public static final class FileOverride {
        /** The path of the file, workspace-relative and '/'-separated. */
        public final String path;

        /** The identity of the package whose file it was. */
        public final String owner;

        /** The SHA-256 of the saved copy in {@code .lip/overrides/<backup>}. */
        public final String backup;

        /** Whether the saved copy had mode 0755 off Windows. */
        public final boolean executable;

        public FileOverride(String path, String owner, String backup, boolean executable) { throw new UnsupportedOperationException(); }
    }

    /** Reads a state file; throws {@link StateFormatException} when it is not valid. */
    public static StateFile parse(byte[] data) { throw new UnsupportedOperationException(); }

    /** The state file as JSON (UTF-8, indented). */
    public byte[] toJson() { throw new UnsupportedOperationException(); }
}
