package org.levimc.lip.packagefile;

import org.levimc.lip.catalog.CatalogModels;
import org.levimc.lip.engine.SemVer;

import java.util.List;

/**
 * The checks of a dependency that read the network: whether its package exists, has its variant, and has a version
 * in its range.
 */
public final class DependencyChecks {
    private DependencyChecks() {
    }

    public static RemoteCheck check(DependencyDraft dependency, PackageLookup lookup) {
        if (lookup.error != null) return new RemoteCheck(RemoteStatus.UNKNOWN, RemoteReason.CANNOT_CHECK, lookup.error);
        String variant = variant(dependency.key);
        if (lookup.detail != null && !variant.isEmpty() && !anyHasVariant(lookup.detail, variant)) {
            return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VARIANT, variant);
        }
        List<SemVer> versions = lookup.versionsOf(variant);
        if (versions.isEmpty()) return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NOT_FOUND, null);
        SemVer.Range range = SemVer.Range.parse(dependency.range);
        if (range == null) {
            // The range is wrong itself: the local check says so.
            return new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, versions.get(0).toString());
        }
        for (SemVer v : versions) {
            if (range.matches(v)) return new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, v.toString());
        }
        return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VERSION_IN_RANGE, versions.get(0).toString());
    }

    /** The variant of the key of a dependency: what follows its '#', or "". */
    public static String variant(String key) {
        int hash = key.indexOf('#');
        return hash < 0 ? "" : key.substring(hash + 1);
    }

    private static boolean anyHasVariant(CatalogModels.Detail detail, String variant) {
        if (detail.versions == null) return false;
        for (CatalogModels.Detail.Version v : detail.versions) {
            if (PackageLookup.hasVariant(v, variant)) return true;
        }
        return false;
    }
}
