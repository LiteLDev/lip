package org.levimc.lip.packagefile;

import org.levimc.lip.catalog.Detail;
import org.levimc.lip.catalog.DetailVersion;
import org.levimc.lip.internal.SemVerCore;

import java.util.List;

final class DependencyChecks {
    private DependencyChecks() {
    }

    public static RemoteCheck check(DependencyDraft dependency, PackageLookup lookup) {
        if (lookup.error != null) return new RemoteCheck(RemoteStatus.UNKNOWN, RemoteReason.CANNOT_CHECK, lookup.error);
        String variant = variant(dependency.key);
        if (lookup.detail != null && !variant.isEmpty() && !anyHasVariant(lookup.detail, variant)) {
            return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VARIANT, variant);
        }
        List<SemVerCore> versions = lookup.versionsOf(variant);
        if (versions.isEmpty()) return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NOT_FOUND, null);
        SemVerCore.Range range = SemVerCore.Range.parse(dependency.range);
        if (range == null) {
            return new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, versions.get(0).toString());
        }
        for (SemVerCore v : versions) {
            if (range.matches(v)) return new RemoteCheck(RemoteStatus.VALID, RemoteReason.NEWEST_IN_RANGE, v.toString());
        }
        return new RemoteCheck(RemoteStatus.INVALID, RemoteReason.NO_VERSION_IN_RANGE, versions.get(0).toString());
    }

    public static String variant(String key) {
        int hash = key.indexOf('#');
        return hash < 0 ? "" : key.substring(hash + 1);
    }

    private static boolean anyHasVariant(Detail detail, String variant) {
        if (detail.versions() == null) return false;
        for (DetailVersion v : detail.versions()) {
            if (PackageLookup.hasVariant(v, variant)) return true;
        }
        return false;
    }
}
