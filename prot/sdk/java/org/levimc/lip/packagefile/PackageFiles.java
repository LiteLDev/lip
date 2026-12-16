// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.io.File;
import java.io.IOException;
import java.util.List;

/** Creates the package file of a package repository: lip pkg init and lip pkg migrate (prot/lip-pkg.1.scd). */
public final class PackageFiles {
    private PackageFiles() { throw new UnsupportedOperationException(); }

    /** The version that {@link #init} writes. */
    public static final String INITIAL_VERSION = "0.1.0";

    /** The side of the entry that {@link #init} writes. */
    public static final String INITIAL_SIDE = "server";

    /** The platform of the entry that {@link #init} writes. */
    public static final String INITIAL_PLATFORM = "win-x64";

    /**
     * The package file that lip pkg init writes for a package id: exactly the members of
     * {@code { "format": 4, "id": "<id>", "version": "0.1.0", "variants": { "": [ { "side": "server",
     * "platform": "win-x64" } ] } }}.
     */
    public static JsonObject initial(String id) { throw new UnsupportedOperationException(); }

    /** Why a string is not a package id (prot/lip-package.7.scd, "Package ids"); null when it is one. */
    public static String checkId(String id) { throw new UnsupportedOperationException(); }

    /**
     * lip pkg init (prot/lip-pkg.1.scd, "lip pkg init"): writes {@code lip.toml} in a directory with
     * {@link #initial} of the package id, which the caller asked the user for ({@link #checkId}). Throws
     * {@link PackageFileException} when the id is not a package id or when {@code lip.toml} exists, which it does not
     * replace, and {@link IOException} when it cannot be written.
     */
    public static void init(File directory, String id) throws PackageFileException, IOException { throw new UnsupportedOperationException(); }

    /**
     * lip pkg migrate (prot/lip-compatibility.7.scd, "lip pkg migrate"): writes atomically, as {@code lip.toml} in a
     * directory, a package file migrated from the {@code tooth.json} there, then deletes {@code tooth.json}. Values
     * the result needs are asked for through the asker before anything is written. Returns notes on what was dropped
     * or converted with another meaning, each naming the field it comes from.
     * <p>
     * Throws {@link PackageFileException}, having changed nothing, when {@code lip.toml} exists, {@code tooth.json} is
     * missing or is not one that prot/lip-compatibility.7.scd, "tooth.json" reads, the user cannot be asked, or the
     * result would not be a valid package file; and {@link IOException} when a file cannot be read, written or
     * deleted.
     */
    public static List<String> migrate(File directory, Asker asker) throws PackageFileException, IOException { throw new UnsupportedOperationException(); }
}
