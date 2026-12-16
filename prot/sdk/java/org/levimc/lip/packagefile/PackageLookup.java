// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import org.levimc.lip.catalog.CatalogModels;
import org.levimc.lip.engine.SemVer;
import java.util.List;

/**
 * What the editor found out about a package on the network: its file of the catalogue (prot/lip-tui.1.scd,
 * "Catalogue") when the catalogue lists it, otherwise the versions of its version tags, or of the server; or why it
 * could not find out.
 */
public final class PackageLookup {
    private PackageLookup() { throw new UnsupportedOperationException(); }

    /** The file of the catalogue; null when the catalogue does not list the package. */
    public final CatalogModels.Detail detail;

    /** The versions found otherwise; empty when {@link #detail} is set. */
    public final List<SemVer> versions;

    /** Why nothing could be found out; null when something was. */
    public final String error;

    public static PackageLookup of(CatalogModels.Detail detail) { throw new UnsupportedOperationException(); }

    public static PackageLookup of(List<SemVer> versions) { throw new UnsupportedOperationException(); }

    public static PackageLookup failed(String error) { throw new UnsupportedOperationException(); }

    /** The versions of the package that have the variant, from highest to lowest. */
    public List<SemVer> versionsOf(String variant) { throw new UnsupportedOperationException(); }
}
