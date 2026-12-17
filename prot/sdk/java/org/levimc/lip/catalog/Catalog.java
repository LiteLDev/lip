// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

import org.levimc.lip.host.Host;
import org.levimc.lip.versions.GameVersion;

/** Operations and constants of the module {@code catalog} (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd). */
public final class Catalog {
    private Catalog() { throw new UnsupportedOperationException(); }

    public static final List<String> SORTS = null;

    public static final List<FeaturedTag> FEATURED_TAGS = null;

    public static CatalogClient open(CatalogOptions options, Host host) { throw new UnsupportedOperationException(); }

    public static List<Package> search(List<Package> packages, Query query) { throw new UnsupportedOperationException(); }

    public static Facets facets(List<Package> packages) { throw new UnsupportedOperationException(); }

    public static List<String> categories(Package pkg) { throw new UnsupportedOperationException(); }

    public static String licenseFamily(String license) { throw new UnsupportedOperationException(); }

    public static List<String> offeredVariants(DetailVersion version, String side, String platform) { throw new UnsupportedOperationException(); }

    public static String installVariant(Detail detail, String version, String variant) { throw new UnsupportedOperationException(); }

    public static String legacyClientBase(String variant) { throw new UnsupportedOperationException(); }

    public static boolean fits(DetailVersion version, String variant, GameVersion game, String loader) { throw new UnsupportedOperationException(); }

    public static boolean runsOn(DetailVersion version, String variant, GameVersion game, LoaderList loaders) { throw new UnsupportedOperationException(); }

    public static InstallPlan decide(PlanInput input) { throw new UnsupportedOperationException(); }

    public static SetupTarget setupTarget(List<String> loaderRanges, List<String> gameRanges,
            LoaderList loaders, List<GameVersion> games) { throw new UnsupportedOperationException(); }
}
