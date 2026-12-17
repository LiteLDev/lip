package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import org.levimc.lip.catalog.Detail;
import org.levimc.lip.catalog.DetailVersion;
import org.levimc.lip.internal.SemVerCore;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

final class PackageLookup {
    public final Detail detail;
    public final List<SemVerCore> versions;
    public final String error;

    private PackageLookup(Detail detail, List<SemVerCore> versions, String error) {
        this.detail = detail;
        this.versions = Collections.unmodifiableList(new ArrayList<>(versions));
        this.error = error;
    }

    public static PackageLookup of(Detail detail) {
        return new PackageLookup(detail, Collections.emptyList(), null);
    }

    public static PackageLookup of(List<SemVerCore> versions) {
        return new PackageLookup(null, versions, null);
    }

    public static PackageLookup failed(String error) {
        return new PackageLookup(null, Collections.emptyList(), error);
    }

    public List<SemVerCore> versionsOf(String variant) {
        List<SemVerCore> out = new ArrayList<>();
        if (detail == null) {
            out.addAll(versions);
        } else if (detail.versions() != null) {
            for (DetailVersion v : detail.versions()) {
                if (!hasVariant(v, variant)) continue;
                SemVerCore parsed = SemVerCore.parse(v.version());
                if (parsed != null) out.add(parsed);
            }
        }
        out.sort(Collections.reverseOrder());
        return out;
    }

    static boolean hasVariant(DetailVersion version, String variant) {
        if (version.variants() == null) return variant.isEmpty();
        if (version.variants().containsKey(variant)) return true;
        Integer format = version.format();
        if (format != null && format == 4 || !ToothCompat.isClientBuildLabel(variant)) return false;
        String server = variant.equals("client") ? "" : variant.substring("client_".length());
        List<org.levimc.lip.catalog.Entry> entries = version.variants().get(server);
        if (entries == null) return false;
        for (org.levimc.lip.catalog.Entry e : entries) {
            if ("client".equals(e.side())) return true;
        }
        return false;
    }
}
