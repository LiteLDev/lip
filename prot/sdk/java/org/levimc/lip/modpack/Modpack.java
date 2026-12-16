// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.PackageEngine;
import org.levimc.lip.versions.GameVersion;

/** The operations of the module modpack (prot/lip-sdk.3.scd, "modpack"; prot/lip-pkg.1.scd, "lip pkg export"). */
public final class Modpack {
    /** The file extension of a modpack, shared by lip and the launchers. */
    public static final String EXTENSION = ".mcmodpack";

    private Modpack() { throw new UnsupportedOperationException(); }

    /**
     * The content of {@code workspace} and what it needs, given its state file {@code state}, whose platform is that of
     * the archive that {@link ModpackPlan#write} writes, and its game {@code game}. A server workspace (the build hint "windows" or "linux") shares its packs and its worlds
     * ({@code worlds/}); a client instance, whose game data the host keeps where it likes, shares none: a launcher
     * names its game data with {@link #plan(File, PackageEngine.State, GameVersion, File, Cancel)}.
     */
    public static ModpackPlan plan(File workspace, PackageEngine.State state, GameVersion game, Cancel cancel)
            throws LipException { throw new UnsupportedOperationException(); }

    /**
     * {@link #plan(File, PackageEngine.State, GameVersion, Cancel)} with the game data {@code gameData}: for a client
     * instance its {@code games/com.mojang} (worlds in {@code minecraftWorlds/}), for a server workspace the workspace
     * itself (worlds in {@code worlds/}); null shares no packs and worlds. Fails with {@code ERR_PKG_INVALID_ARGUMENT}
     * when {@code state} or {@code game} is null or the build hint of the game is not "", "windows" or "linux", and with
     * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired.
     */
    public static ModpackPlan plan(File workspace, PackageEngine.State state, GameVersion game, File gameData,
            Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** Whether a file name has the modpack extension ({@link #EXTENSION}), in any case. */
    public static boolean isModpackFile(String fileName) { throw new UnsupportedOperationException(); }

    /**
     * The file name of an export: "&lt;name&gt;-&lt;version&gt;.mcmodpack", the name being the slug of the id when
     * empty; characters that a file name cannot hold become '_'.
     */
    public static String fileName(ModpackMeta meta) { throw new UnsupportedOperationException(); }

    /** A path segment of a module path for a name: lowercase ASCII letters, digits and '-', or "modpack". */
    public static String slug(String name) { throw new UnsupportedOperationException(); }
}
