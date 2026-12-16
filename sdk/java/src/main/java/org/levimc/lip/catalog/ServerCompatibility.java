package org.levimc.lip.catalog;

import org.levimc.lip.engine.SemVer;
import org.levimc.lip.ids.Dependency;
import org.levimc.lip.ids.DependencyKind;
import org.levimc.lip.ids.PackageId;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * The variants that the catalogue offers to a server, and whether a version fits a workspace of the server
 * (lip-catalog(7), "Offered variants" and "Compatibility of the server"): what the catalogue tells before anything is
 * installed; installing decides.
 */
public final class ServerCompatibility {
    /** The platform of the entries of a server that are installed; an entry that names no platform is of it. */
    public static final String PLATFORM = "win-x64";

    private ServerCompatibility() {
    }

    /**
     * The variants that a version offers to a server: those that have an entry for a server, the default variant ("")
     * first, the others in the order of the file, but for a legacy client variant ("client", "client_&lt;y&gt;") of a
     * version not of format 4; the default variant alone when the version has no variants.
     */
    public static List<String> offeredVariants(CatalogModels.Detail.Version v) {
        if (v == null) return Collections.emptyList();
        if (v.variants == null) return Collections.singletonList("");
        List<String> out = new ArrayList<>();
        boolean format4 = v.format != null && v.format == 4;
        for (Map.Entry<String, List<CatalogModels.Detail.Entry>> e : v.variants.entrySet()) {
            String name = e.getKey();
            if (name == null || out.contains(name)) continue;
            if (!format4 && LegacyVariants.base(name) != null) continue;
            for (CatalogModels.Detail.Entry entry : CatalogModels.Detail.list(e.getValue())) {
                if (entry != null && "server".equals(entry.side)) {
                    if (name.isEmpty()) out.add(0, name);
                    else out.add(name);
                    break;
                }
            }
        }
        return out;
    }

    /**
     * The variant that a server is offered first of a file: that of its "latest" when its latest version offers it,
     * else the first the latest version offers; null when it offers none. The latest version is the first that is
     * not a prerelease, else the first (lip-catalog(7), "Versions and variants").
     */
    public static String firstOffered(CatalogModels.Detail d) {
        if (d == null) return null;
        List<String> listed = new ArrayList<>();
        for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) if (v != null) listed.add(v.version);
        String latest = CatalogModels.Versions.pickTargetVersion(listed);
        for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
            if (v == null || v.version == null || !v.version.equals(latest)) continue;
            List<String> offered = offeredVariants(v);
            if (d.latest != null && d.latest.variant != null && offered.contains(d.latest.variant)) return d.latest.variant;
            return offered.isEmpty() ? null : offered.get(0);
        }
        return null;
    }

    /**
     * Whether a variant of a version fits a workspace of the server whose game and loader versions are game and loader
     * (null for none). The version must offer the variant ({@link #offeredVariants}). When the catalogue says which
     * games the version runs on as a server, the release of game must be one of them. Then a version without variants
     * fits; otherwise one entry of the variant for a server of {@link #PLATFORM} must have every range of a
     * dependency on LeviLamina contain loader, and, unless the catalogue said the games, every range of a dependency
     * on the game contain game. A range that is not one rules nothing out, but still needs what it names installed.
     */
    public static boolean isCompatible(CatalogModels.Detail.Version v, String variant, String game, String loader) {
        if (v == null || variant == null || !offeredVariants(v).contains(variant)) return false;
        List<String> games = v.games == null ? null : v.games.server;
        if (games != null && !runsOn(games, game)) return false;
        if (v.variants == null) return true;
        for (CatalogModels.Detail.Entry entry : CatalogModels.Detail.list(v.variants.get(variant))) {
            if (entry == null || !"server".equals(entry.side)) continue;
            if (entry.platform != null && !entry.platform.isEmpty() && !PLATFORM.equals(entry.platform)) continue;
            boolean fits = true;
            if (entry.deps != null) {
                for (Map.Entry<String, String> dep : entry.deps.entrySet()) {
                    Dependency k;
                    try {
                        k = Dependency.classify(dep.getKey(), dep.getValue());
                    } catch (IllegalArgumentException invalid) {
                        continue; // a key that is not valid names nothing to check
                    }
                    if (k.kind() == DependencyKind.NORMAL && CatalogStrings.asciiEqualsIgnoreCase(k.id(), PackageId.LEVILAMINA)) {
                        fits = contains(dep.getValue(), loader);
                    } else if (k.kind() == DependencyKind.VIRTUAL && games == null) {
                        fits = contains(dep.getValue(), game);
                    }
                    if (!fits) break;
                }
            }
            if (fits) return true;
        }
        return false;
    }

    /** The versions of a file that fit a workspace of the server in a variant, in the order of the file. */
    public static List<CatalogModels.Detail.Version> versions(CatalogModels.Detail d, String variant, String game, String loader) {
        List<CatalogModels.Detail.Version> out = new ArrayList<>();
        if (d != null) {
            for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
                if (isCompatible(v, variant, game, loader)) out.add(v);
            }
        }
        return out;
    }

    /** Whether the release of a game version (1.21.50, 1.21.50-patch.1) is one of games; false for no game. */
    private static boolean runsOn(List<String> games, String game) {
        SemVer v = game == null ? null : SemVer.parse(org.levimc.lip.versions.Versions.normalizeSemverInput(game));
        return v != null && games.contains(v.major + "." + v.minor + "." + v.patch);
    }

    /** Whether a range contains an installed version: false for none; true when either is not one. */
    private static boolean contains(String range, String installed) {
        if (installed == null) return false;
        SemVer.Range r = SemVer.Range.parse(range == null ? "" : range);
        SemVer v = SemVer.parse(org.levimc.lip.versions.Versions.normalizeSemverInput(installed));
        return r == null || v == null || r.matches(v);
    }
}
