// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;

/**
 * The variants that the catalogue offers to a server, and whether a version fits a workspace of the server
 * (prot/lip-catalog.7.scd, "Offered variants" and "Compatibility of the server"): what the catalogue tells before
 * anything is installed; installing decides.
 */
public final class ServerCompatibility {
    private ServerCompatibility() { throw new UnsupportedOperationException(); }

    /** The platform of the entries of a server that are installed; an entry that names no platform is of it. */
    public static final String PLATFORM = "win-x64";

    /**
     * The variants that a version offers to a server: those that have an entry for a server, the default variant ("")
     * first, the others in the order of the file, but for a legacy client variant ("client", "client_&lt;y&gt;") of a
     * version not of format 4; the default variant alone when the version has no variants.
     */
    public static List<String> offeredVariants(CatalogModels.Detail.Version v) { throw new UnsupportedOperationException(); }

    /**
     * The variant that a server is offered first of a file: that of its "latest" when its latest version offers it,
     * else the first the latest version offers; null when it offers none.
     */
    public static String firstOffered(CatalogModels.Detail d) { throw new UnsupportedOperationException(); }

    /**
     * Whether a variant of a version fits a workspace of the server whose game and loader versions are game and loader
     * (null for none), as prot/lip-catalog.7.scd, "Compatibility of the server", defines.
     */
    public static boolean isCompatible(CatalogModels.Detail.Version v, String variant, String game, String loader) { throw new UnsupportedOperationException(); }

    /** The versions of a file that fit a workspace of the server in a variant, in the order of the file. */
    public static List<CatalogModels.Detail.Version> versions(CatalogModels.Detail d, String variant, String game, String loader) { throw new UnsupportedOperationException(); }
}
