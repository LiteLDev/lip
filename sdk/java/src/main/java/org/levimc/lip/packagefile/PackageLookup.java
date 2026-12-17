package org.levimc.lip.packagefile;

import org.levimc.lip.catalog.CatalogModels;
import org.levimc.lip.engine.SemVer;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/**
 * What the editor found out about a package on the network: its file of the catalogue (prot/lip-tui.1.scd,
 * "Catalogue") when the catalogue lists it, otherwise the versions of its version tags, or of the server; or why it
 * could not find out.
 */
final class PackageLookup {
    /** The file of the catalogue; null when the catalogue does not list the package. */
    public final CatalogModels.Detail detail;

    /** The versions found otherwise; empty when {@link #detail} is set. */
    public final List<SemVer> versions;

    /** Why nothing could be found out; null when something was. */
    public final String error;

    private PackageLookup(CatalogModels.Detail detail, List<SemVer> versions, String error) {
        this.detail = detail;
        this.versions = Collections.unmodifiableList(new ArrayList<>(versions));
        this.error = error;
    }

    public static PackageLookup of(CatalogModels.Detail detail) {
        return new PackageLookup(detail, Collections.emptyList(), null);
    }

    public static PackageLookup of(List<SemVer> versions) {
        return new PackageLookup(null, versions, null);
    }

    public static PackageLookup failed(String error) {
        return new PackageLookup(null, Collections.emptyList(), error);
    }

    /** The versions of the package that have the variant, from highest to lowest. */
    public List<SemVer> versionsOf(String variant) {
        List<SemVer> out = new ArrayList<>();
        if (detail == null) {
            out.addAll(versions);
        } else if (detail.versions() != null) {
            for (CatalogModels.Detail.Version v : detail.versions()) {
                if (!hasVariant(v, variant)) continue;
                SemVer parsed = SemVer.parse(v.version());
                if (parsed != null) out.add(parsed);
            }
        }
        out.sort(Collections.reverseOrder());
        return out;
    }

    /**
     * Whether a version of the catalogue has an entry of the variant: a version whose variants the file does not list
     * has the default one only. A version read from a tooth.json has the variant "client", or "client_" followed by
     * y, when it has a client build: the catalogue lists that build under "", or y (the package itself still has the
     * label, which a launcher installs on a client).
     */
    static boolean hasVariant(CatalogModels.Detail.Version version, String variant) {
        if (version.variants() == null) return variant.isEmpty();
        if (version.variants().containsKey(variant)) return true;
        Integer format = version.format();
        if (format != null && format == 4 || !ToothCompat.isClientBuildLabel(variant)) return false;
        String server = variant.equals("client") ? "" : variant.substring("client_".length());
        List<CatalogModels.Detail.Entry> entries = version.variants().get(server);
        if (entries == null) return false;
        for (CatalogModels.Detail.Entry e : entries) {
            if ("client".equals(e.side())) return true;
        }
        return false;
    }
}
