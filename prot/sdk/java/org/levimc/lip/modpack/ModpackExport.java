// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

import java.io.File;
import java.io.IOException;
import java.io.OutputStream;
import java.util.List;
import java.util.Set;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.engine.PackageEngine;

/**
 * Exports an instance as a modpack (LiteLDev/LeviLauncher#311, LiteLDev/lip#513): a ZIP archive with {@code lip.toml}
 * at its root, shared as a {@code .mcmodpack} file. Every export is a modpack: its entry depends on "@modpack",
 * on the game version of the instance (the game dependency, as a.b.c: {@code github.com/LiteLDev/minecraft} for a
 * client instance, whose entry has the side "client", and {@code github.com/LiteLDev/minecraft#<build hint>} for a
 * server workspace, whose entry has the side "server"; never the legacy {@code bds}) and on LeviLamina when the instance has it. Every package installed from a
 * remote repository (a GitHub id, curseforge.com/*, LeviLamina) is not bundled but becomes an exact-version dependency
 * ({@code Dependency}); only local content is embedded. Content packages ({@code levimc.internal/...}) and content no
 * package installed become embedded assets, never dependencies or files: mod folders as {@code mcmod}, packs as
 * {@code mcpack}, add-ons as {@code mcaddon} and worlds as {@code mcworld} (each with {@code src}). The files of other
 * packages installed from a file or URL go under {@code files/}, and the configuration of every mod under
 * {@code config/mcmod/} (also listed in {@code preserve}), in lip's layout
 * ({@code content/mcmod|mcpack|mcaddon|mcworld/}). Game files and {@code .lip/} are never bundled. What can be left
 * out is chosen by the set of the ids of the items and dependencies left out.
 */
public final class ModpackExport {
    private ModpackExport() { throw new UnsupportedOperationException(); }

    /** What an item of a plan is (lip-sdk(3), "modpack"). */
    public enum Kind {
        /** A mod folder that no package installed, or a mod imported as its content package. */
        MOD,
        /** A behaviour pack (or an add-on with one) that no package installed. */
        BEHAVIOR_PACK,
        /** A resource pack (or an add-on with one and no behaviour pack) that no package installed. */
        RESOURCE_PACK,
        /** A skin pack (or an add-on of skin packs only) that no package installed. */
        SKIN_PACK,
        /** A world that no package installed. */
        WORLD,
        /** The configuration files of a mod. */
        CONFIG,
        /** The files of a package installed from a local file or URL. */
        FILE;

        /** Its name in lip-sdk(3), such as {@code behaviorPack}; the prefix of the ids of its items. */
        public String value() { throw new UnsupportedOperationException(); }
    }

    /**
     * A package installed from outside the instance, which the export depends on at its exact version instead of
     * embedding it.
     */
    public static final class Dependency {
        private Dependency() { throw new UnsupportedOperationException(); }

        /** Identifies it in a selection: "dependency:" and its identity. */
        public String id() { throw new UnsupportedOperationException(); }

        /** The package identity (id, then '#' and the variant when not ""). */
        public String identity() { throw new UnsupportedOperationException(); }

        /** The exact range of its version. */
        public String range() { throw new UnsupportedOperationException(); }

        /** Cannot be left out: LeviLamina. */
        public boolean required() { throw new UnsupportedOperationException(); }
    }

    /** An installed package as an export sees it. */
    public static final class Pkg {
        private Pkg() { throw new UnsupportedOperationException(); }

        public static List<Pkg> of(List<PackageEngine.Installed> installed) { throw new UnsupportedOperationException(); }
    }

    /** One thing an export can share. */
    public static final class Item {
        private Item() { throw new UnsupportedOperationException(); }

        /** Identifies it in a selection, e.g. "world:abc=". */
        public String id() { throw new UnsupportedOperationException(); }

        public Kind kind() { throw new UnsupportedOperationException(); }

        /** What to show: the package identity, the world or pack name, the mod folder. */
        public String name() { throw new UnsupportedOperationException(); }

        /** The version of a pack, mod or package of files; the folder of a world. */
        public String detail() { throw new UnsupportedOperationException(); }

        /** The bytes it puts into the archive. */
        public long size() { throw new UnsupportedOperationException(); }

        /** For configuration, the item or {@link Dependency} whose leaving out leaves it out too; else null. */
        public String owner() { throw new UnsupportedOperationException(); }
    }

    /** What exporting an instance shares. */
    public static final class Plan {
        private Plan() { throw new UnsupportedOperationException(); }

        /** The dependencies, LeviLamina first. */
        public List<Dependency> dependencies() { throw new UnsupportedOperationException(); }

        /** What it can embed. */
        public List<Item> items() { throw new UnsupportedOperationException(); }

        /**
         * The game version of the instance as a.b.c, the exact range of the game dependency; null when it is unknown
         * or no version a.b.c, and the instance cannot be exported ({@link #manifest} refuses it).
         */
        public String game() { throw new UnsupportedOperationException(); }
        /**
         * The build hint of the game of the instance (lip-package(7), "The game"): "" for a client instance, "windows"
         * or "linux" for a server workspace; the variant of the game dependency and, when not "", the side "server".
         */
        public String gameBuildHint() { throw new UnsupportedOperationException(); }

        /** The exact range of LeviLamina when the instance has it, else null (a modpack without a loader). */
        public String leviLamina() { throw new UnsupportedOperationException(); }

        /** The items an export with the ids {@code excluded} left out writes: configuration goes with its owner. */
        public List<Item> chosen(Set<String> excluded) { throw new UnsupportedOperationException(); }

        /** The dependencies an export with the ids {@code excluded} left out depends on: required ones always. */
        public List<Dependency> chosenDependencies(Set<String> excluded) { throw new UnsupportedOperationException(); }

        /** The bytes the chosen items put into the archive. */
        public long size(Set<String> excluded) { throw new UnsupportedOperationException(); }
    }

    /** What the package file says about the pack. */
    public static final class Meta {
        public String id() { throw new UnsupportedOperationException(); }

        public String version() { throw new UnsupportedOperationException(); }

        public String name() { throw new UnsupportedOperationException(); }

        public Meta(String id, String version, String name) { throw new UnsupportedOperationException(); }

        /** The defaults for an instance named {@code name}: id modpack.local/&lt;slug&gt;, version 1.0.0. */
        public static Meta defaults(String name) { throw new UnsupportedOperationException(); }
    }

    /** Told the bytes read of the total. */
    public interface Progress {
        void onProgress(long done, long total);
    }

    public static final String LEVILAMINA_ID = "github.com/LiteLDev/LeviLamina";

    /** The file extension of a modpack, shared by lip and the launchers. */
    public static final String EXTENSION = ".mcmodpack";

    /** The file name of an export: "&lt;name&gt;-&lt;version&gt;.mcmodpack", the name being the slug of the id when empty. */
    public static String fileName(Meta meta) { throw new UnsupportedOperationException(); }

    /** A path segment of a module path for a name: lowercase ASCII letters, digits and '-', or "modpack". */
    public static String slug(String name) { throw new UnsupportedOperationException(); }

    /**
     * Reads what exporting the instance at {@code root} shares: its packages (in installation order), the platform of
     * the exported entry, {@code gameData} (its {@code games/com.mojang}, or null when its game data is not its
     * own: no worlds and packs are then shared), and its game version (null when unknown; see {@link Plan#game()}).
     * The export is that of a client instance: {@code plan(root, packages, platform, gameData, gameVersion, "")}.
     */
    public static Plan plan(File root, List<Pkg> packages, String platform, File gameData, String gameVersion) { throw new UnsupportedOperationException(); }

    /**
     * Reads what exporting the instance at {@code root} shares, as {@link #plan(File, List, String, File, String)},
     * for a game of the build hint {@code gameBuildHint} ({@link Plan#gameBuildHint()}): "" for a client instance,
     * whose {@code gameData} is its {@code games/com.mojang} (worlds in {@code minecraftWorlds/}); "windows" or "linux"
     * for a server workspace, whose {@code gameData} is the workspace itself (worlds in {@code worlds/}). Throws
     * IllegalArgumentException for any other build hint, null included.
     */
    public static Plan plan(File root, List<Pkg> packages, String platform, File gameData, String gameVersion,
            String gameBuildHint) { throw new UnsupportedOperationException(); }

    /**
     * The {@code lip.toml} of the export: format 4, the meta, and one entry of the default variant for (client, the
     * plan's platform), or (server, the plan's platform) when {@link Plan#gameBuildHint()} is not "". Throws
     * IllegalArgumentException with lip's words when the meta makes no valid package file, and IllegalStateException
     * when the plan has no game version ({@link Plan#game()}).
     */
    public static byte[] manifest(Plan plan, Set<String> excluded, Meta meta) { throw new UnsupportedOperationException(); }

    /**
     * Writes the export as a ZIP archive to {@code out}. {@code tmpDir} holds the packs and worlds while they are
     * compressed; {@code cancel} (null for none) is polled and makes it throw InterruptedIOException.
     */
    public static void write(Plan plan, Set<String> excluded, Meta meta, OutputStream out, File tmpDir, Progress progress, Cancel cancel) throws IOException { throw new UnsupportedOperationException(); }
}
