// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modorder;

import java.io.File;
import java.io.IOException;
import java.util.List;

import org.levimc.lip.engine.PackageEngine;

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
    private ModOrder() { throw new UnsupportedOperationException(); }

    /** The load order file, relative to the directory {@code mods}. */
    public static final String FILE_NAME = ".load_order.json";

    /** The {@code format_version} written to the load order file. */
    public static final int FORMAT_VERSION = 1;

    /** The files in which earlier versions of LeviLauncher for Android kept the preferred order, in {@code mods}. */
    public static final String LEGACY_ORDER_FILE_NAME = "mods_load_order.json";

    public static final String LEGACY_CONFIG_FILE_NAME = "mods_config.json";

    public static final String LEGACY_MIGRATED_CONFIG_FILE_NAME = "mods_config.json.migrated";

    /** The load order of the mod directories of {@code instanceDir}, without a preferred order. */
    public static List<String> compute(File instanceDir) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The load order of the mod directories of {@code instanceDir} (prot/lip-modorder.5.scd, "Writing"), computed from them
     * and its state file; {@code preferred} is the preferred order of names that the launcher keeps for the instance,
     * null for none. Null when the instance has no directory {@code mods}.
     */
    public static List<String> compute(File instanceDir, List<String> preferred) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The load order of the mod directories {@code folders} given the state file {@code state} of the instance (null
     * for none) and its preferred order {@code preferred} (null for none), as prot/lip-modorder.5.scd, "Writing", computes it.
     */
    public static List<String> order(List<String> folders, PackageEngine.State state, List<String> preferred) { throw new UnsupportedOperationException(); }

    /** Writes the load order file of {@code instanceDir} without a preferred order. */
    public static void write(File instanceDir) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * Computes the load order with the preferred order {@code preferred} (null for none) and writes it atomically to
     * {@code mods/.load_order.json} of {@code instanceDir}, leaving the file alone when its content would not change.
     * Writes nothing when the instance has no directory {@code mods}. A launcher writes it before it starts the game,
     * and a failure to write it does not keep the game from starting.
     */
    public static void write(File instanceDir, List<String> preferred) throws IOException { throw new UnsupportedOperationException(); }

    /** The order in which a reader loads the mod directories of {@code instanceDir}; null when it has no {@code mods}. */
    public static List<String> load(File instanceDir) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The preferred order that the earlier files of LeviLauncher for Android in {@code modsDir} give, by the first of
     * them that exists (prot/lip-modorder.5.scd, "Preferred order"); empty when none gives one.
     */
    public static List<String> legacyPreferred(File modsDir) { throw new UnsupportedOperationException(); }
}
