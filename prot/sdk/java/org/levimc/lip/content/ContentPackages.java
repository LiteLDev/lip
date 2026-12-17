// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.content;

import java.io.File;
import java.io.IOException;
import java.util.List;

/**
 * Content packages (prot/lip-package.7.scd, "Internal packages"): a mod, pack, addon or world that is no LeviMC package becomes
 * the package {@code levimc.internal/<type>/<key>} the launcher defines itself, a {@code lip.toml} with one embedded
 * asset of that type, so that it is installed, listed, exported and uninstalled like any package. The classifier reads
 * the listing of a ZIP archive or folder once, in the order LeviMC package, mod, world, addon or pack.
 */
public final class ContentPackages {
    private ContentPackages() { throw new UnsupportedOperationException(); }

    /** What a ZIP archive or folder is. */
    public enum Type {
        /** A LeviMC package: lip.toml or tooth.json at its root; installed as it is. */
        PACKAGE,
        MOD,
        WORLD,
        ADDON,
        PACK;

        Type() { throw new UnsupportedOperationException(); }

        /** The asset type, which is also the second segment of the id and the file extension; null for a package. */
        public final String asset;
    }

    /** The files of a ZIP archive or folder ('/'-separated, without directories) and their bytes. */
    public interface Listing {
        List<String> files();

        /** The bytes of a file of the listing, or null when it has none. */
        byte[] read(String path) throws IOException;
    }

    /** What the classifier found: the type and, for content, the id, version and name of its content package. */
    public static final class Content {
        private Content() { throw new UnsupportedOperationException(); }

        public final Type type;

        /** {@code levimc.internal/<type>/<key>}; null for a LeviMC package. */
        public final String id;

        /** a.b.c from the manifest, else 0.0.0; null for a LeviMC package. */
        public final String version;

        /** What to call it: the mod name, the pack's header.name, the level name, else the file name. */
        public final String name;
    }

    /** The domain of the packages the launcher defines itself; it is never shown ({@link org.levimc.lip.catalog.LegacyVariants#displayIdentity}). */
    public static final String INTERNAL = "levimc.internal/";

    /** The name of the content file of a content package whose content has no name ({@code content.<type>}). */
    public static final String ASSET = "content";

    /**
     * Classifies a ZIP archive or folder named {@code fileName}: a LeviMC package (lip.toml or tooth.json at its root),
     * then a mod (the root manifest.json of a mod, as a .mcmod has it), a world (a level.dat), an addon (several packs,
     * or a .mcpack inside) or a pack (one pack). A .mcpack, .mcaddon, .mcworld or .mctemplate is only its own type, a
     * .mcmod a package or a mod. Null when it is none of them.
     */
    public static Content classify(Listing listing, String fileName) throws IOException { throw new UnsupportedOperationException(); }

    /** Classifies a local ZIP archive or folder ({@link #classify}). */
    public static Content classify(File archiveOrFolder, String fileName) throws IOException { throw new UnsupportedOperationException(); }

    /** Whether an id is of a content package ({@code levimc.internal/...}). */
    public static boolean isContent(String id) { throw new UnsupportedOperationException(); }
}
