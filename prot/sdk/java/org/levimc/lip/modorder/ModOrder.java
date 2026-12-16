// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modorder;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.PackageEngine;

import java.io.File;
import java.io.IOException;
import java.util.List;
import java.util.Map;

/**
 * The load order of the mods of an instance, kept in {@code mods/.load_order.json} (prot/lip-modorder.5.scd).
 * <p>
 * A launcher writes the file before it starts the game ({@link #write}): a mod directory comes after the mod
 * directories of the packages that its package depends on, directly or through other installed packages (as the
 * state file records them); mod directories of packages that depend on each other form one group; mod directories
 * that do not depend on each other keep the preferred order, the names the launcher keeps for the instance followed
 * by the other directories by name. A reader loads the mod directories in the order of the file ({@link #load}).
 * <p>
 * Earlier versions of LeviLauncher for Android kept a preferred order in other files of {@code mods}, which
 * {@link #legacyPreferred} reads.
 */
public final class ModOrder {
    /** The load order file, relative to the directory {@code mods}. */
    public static final String FILE_NAME = ".load_order.json";
    /** The {@code format_version} written to the load order file. */
    public static final int FORMAT_VERSION = 1;

    /** The files in which earlier versions of LeviLauncher for Android kept the preferred order, in {@code mods}. */
    public static final String LEGACY_ORDER_FILE_NAME = "mods_load_order.json";
    public static final String LEGACY_CONFIG_FILE_NAME = "mods_config.json";
    public static final String LEGACY_MIGRATED_CONFIG_FILE_NAME = "mods_config.json.migrated";

    private ModOrder() { throw new UnsupportedOperationException(); }

    /**
     * The mod directories of an instance: the directories directly in {@code modsDir} whose names do not start with
     * {@code .}, in no particular order; null when {@code modsDir} does not exist.
     */
    public static List<String> folders(File modsDir) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The load order of the mod directories of {@code instanceDir} (prot/lip-modorder.5.scd, "Writing"), computed from them
     * and its state file; {@code preferred} is the preferred order of names that the launcher keeps for the instance,
     * null for none. Null when the instance has no directory {@code mods}. Fails with {@code ERR_PKG_TASK_CANCELLED}
     * when {@code cancel} fired, and with {@code ERR_PKG_OPERATION_FAILED} when the directory cannot be read.
     */
    public static List<String> compute(File instanceDir, List<String> preferred, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The load order of the mod directories {@code folders} given the state file {@code state} of the instance (null
     * for none) and its preferred order {@code preferred} (null for none), as prot/lip-modorder.5.scd, "Writing", computes it.
     */
    public static List<String> order(List<String> folders, PackageEngine.State state, List<String> preferred) { throw new UnsupportedOperationException(); }

    /** A mod directory and the index of the package that owns it, -1 for none. */
    private static final class Node {
    }

    /** The content of a load order file that holds {@code order}: {@code format_version} 1, indented, with a final newline. */
    public static byte[] content(List<String> order) { throw new UnsupportedOperationException(); }

    /**
     * Computes the load order with the preferred order {@code preferred} (null for none) and writes it atomically to
     * {@code mods/.load_order.json} of {@code instanceDir}, leaving the file alone when its content would not change.
     * Writes nothing when the instance has no directory {@code mods}. A launcher writes it before it starts the game,
     * and a failure to write it does not keep the game from starting. Fails as {@link #compute} does.
     */
    public static void write(File instanceDir, List<String> preferred, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The order in which a reader loads the mod directories {@code folders} given the content of the load order file,
     * null when there is none (prot/lip-modorder.5.scd, "Reading"): first the mod directories that its {@code order} names,
     * in its order, each name compared with the names ignoring case, each mod directory at most once; then the others,
     * in ordinal order of their names. A file that is not a JSON file, or that does not hold an object whose
     * {@code order} is an array, gives the ordinal order of the names.
     */
    public static List<String> loadOrder(List<String> folders, byte[] file) { throw new UnsupportedOperationException(); }

    /**
     * The order in which a reader loads the mod directories of {@code instanceDir}; null when it has no {@code mods}.
     * Fails as {@link #compute} does.
     */
    public static List<String> load(File instanceDir, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The preferred order that the earlier files of LeviLauncher for Android in {@code modsDir} give, by the first of
     * them that exists (prot/lip-modorder.5.scd, "Preferred order"); empty when none gives one.
     */
    public static List<String> legacyPreferred(File modsDir) { throw new UnsupportedOperationException(); }

    /** {@link #legacyPreferred} over the contents of the files that exist, by name. */
    public static List<String> legacyPreferredFrom(Map<String, byte[]> files) { throw new UnsupportedOperationException(); }
}
