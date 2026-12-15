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
import java.util.function.BooleanSupplier;

import org.levimc.lip.engine.PackageEngine;

/**
 * Exports an instance as a modpack (LiteLDev/LeviLauncher#311, LiteLDev/lip#513): a ZIP archive with {@code lip.toml}
 * at its root, shared as a {@code .mcmodpack} file. Every export is a modpack: its client entry depends on "@modpack",
 * on the game version of the instance (the game dependency, the client game {@code ClientGame}, as a.b.c, always the
 * full name) and on LeviLamina when the instance has it. Every package installed from a remote repository (a GitHub
 * id, curseforge.com/*, LeviLamina) is not bundled but becomes an exact-version dependency; only local content is
 * embedded. Content packages ({@code levimc.internal/...}) and content no package installed become embedded assets,
 * never dependencies or files: mod folders as {@code mcmod}, packs as {@code mcpack}, addons as {@code mcaddon} and
 * worlds as {@code mcworld} (each with {@code src}). The files of other packages installed from a file or URL go under
 * {@code files/}, and the configuration of every mod under {@code config/mcmod/} (also listed in {@code preserve}), in
 * lip's layout ({@code content/mcmod|mcpack|mcaddon|mcworld/}).
 * Game files and {@code .lip/} are never bundled.
 */
public final class ModpackExport {
    private ModpackExport() { throw new UnsupportedOperationException(); }

    public enum Kind {
        DEPENDENCY,
        CONFIG,
        WORLD,
        PACK,
        ADDON,
        MOD,
        LOCAL_PACKAGE;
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
        public final String id;

        public final Kind kind;

        /** What to show: the package identity, the world or pack name, the mod folder. */
        public final String name;

        /** The version of a dependency, pack or mod; the folder of a world. */
        public final String detail;

        /** The bytes it puts into the archive; 0 for a dependency. */
        public long size;

        /** Cannot be left out: LeviLamina. */
        public final boolean required;

        /** For configuration, the item whose leaving out leaves it out too; else null. */
        public final String owner;
    }

    /** What exporting an instance shares. */
    public static final class Plan {
        private Plan() { throw new UnsupportedOperationException(); }

        public final List<Item> items;

        /**
         * The game version of the instance as a.b.c, the exact range of the game dependency; null when it is unknown
         * or no version a.b.c, and the instance cannot be exported ({@link #manifest} refuses it).
         */
        public final String game;

        /** The exact range of LeviLamina when the instance has it, else null (a modpack without a loader). */
        public String leviLamina;

        /** The items an export with {@code excluded} left out writes: required ones always, configuration with its owner. */
        public List<Item> chosen(Set<String> excluded) { throw new UnsupportedOperationException(); }

        /** The bytes the chosen items put into the archive. */
        public long size(Set<String> excluded) { throw new UnsupportedOperationException(); }
    }

    /** What the package file says about the pack. */
    public static final class Meta {
        public final String id;

        public final String version;

        public final String name;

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
     * own: no worlds and packs are then shared), and its game version (null when unknown; see {@link Plan#game}).
     */
    public static Plan plan(File root, List<Pkg> packages, String platform, File gameData, String gameVersion) { throw new UnsupportedOperationException(); }

    /**
     * The {@code lip.toml} of the export: format 4, the meta, and one entry of the default variant for (client, the
     * plan's platform). Throws IllegalArgumentException with lip's words when the meta makes no valid package file,
     * and IllegalStateException when the plan has no game version ({@link Plan#game}).
     */
    public static byte[] manifest(Plan plan, Set<String> excluded, Meta meta) { throw new UnsupportedOperationException(); }

    /**
     * Writes the export as a ZIP archive to {@code out}. {@code tmpDir} holds the packs and worlds while they are
     * compressed; {@code cancel} is polled and makes it throw InterruptedIOException.
     */
    public static void write(Plan plan, Set<String> excluded, Meta meta, OutputStream out, File tmpDir, Progress progress, BooleanSupplier cancel) throws IOException { throw new UnsupportedOperationException(); }
}
