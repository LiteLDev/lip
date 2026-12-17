package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonObject;

import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

/**
 * The checks of the values of a {@link PackageDraft} that need no network, each as prot/lip.toml.5.scd and
 * prot/lip.schema.toml state it: null when the value is valid. A value that holds a template ({@code {{ … }}}) is
 * checked once it is rendered, by {@link #document}.
 */
final class PackageDraftChecks {
    private PackageDraftChecks() {
    }

    /** Whether a text holds a template, which only the rendered package file can be checked for. */
    public static boolean isTemplate(String text) {
        return text.contains("{{");
    }

    public static DraftProblem id(String id) {
        if (id.isEmpty()) return new DraftProblem(DraftProblemKind.REQUIRED);
        if (isTemplate(id)) return null;
        String reason = SourceChecks.checkModulePath(id);
        return reason == null ? null : new DraftProblem(DraftProblemKind.NOT_MODULE_PATH, reason);
    }

    public static DraftProblem version(String version) {
        if (version.isEmpty()) return new DraftProblem(DraftProblemKind.REQUIRED);
        if (isTemplate(version) || SemVerCore.parse(version) != null) return null;
        return version.startsWith("v") && SemVerCore.parse(version.substring(1)) != null
                ? new DraftProblem(DraftProblemKind.LEADING_V, version.substring(1))
                : new DraftProblem(DraftProblemKind.NOT_VERSION);
    }

    public static DraftProblem logo(String logo) {
        return logo.isEmpty() || isTemplate(logo) || logo.startsWith("https://") ? null
                : new DraftProblem(DraftProblemKind.NOT_HTTPS);
    }

    /** The name of a variant, among the names of every variant of the draft. */
    public static DraftProblem variantName(String name, List<String> all) {
        if (!name.isEmpty() && !SourceChecks.isVariant(name)) return new DraftProblem(DraftProblemKind.NOT_VARIANT);
        int same = 0;
        for (String other : all) if (other.equals(name)) same++;
        return same > 1 ? new DraftProblem(DraftProblemKind.DUPLICATE_VARIANT) : null;
    }

    public static DraftProblem side(String side) {
        return isTemplate(side) || isSide(side) ? null : new DraftProblem(DraftProblemKind.NOT_SIDE);
    }

    private static boolean isSide(String s) {
        return s.equals(PackageFileParser.SIDE_SERVER) || s.equals(PackageFileParser.SIDE_CLIENT);
    }

    /** The platform of an entry, among the entries of its variant. */
    public static DraftProblem platform(EntryDraft entry, List<EntryDraft> variant) {
        if (entry.platform.isEmpty()) return new DraftProblem(DraftProblemKind.REQUIRED);
        if (isTemplate(entry.platform)) return null;
        if (isSide(entry.platform)) return new DraftProblem(DraftProblemKind.OLD_PLATFORM);
        if (!PackageFileParser.isPlatform(entry.platform)) return new DraftProblem(DraftProblemKind.NOT_PLATFORM);
        int same = 0;
        for (EntryDraft other : variant) {
            if (other.side.equals(entry.side) && other.platform.equals(entry.platform)) same++;
        }
        return same > 1 ? new DraftProblem(DraftProblemKind.DUPLICATE_ENVIRONMENT) : null;
    }

    /** The key of a dependency, among the dependencies of its entry. */
    public static DraftProblem dependencyKey(DependencyDraft dependency, List<DependencyDraft> entry) {
        if (dependency.key.isEmpty()) return new DraftProblem(DraftProblemKind.REQUIRED);
        if (PackageFileParser.isFakeDependency(dependency.key)) {
            if (!PackageFileParser.isDefinedFakeDependency(dependency.key)) {
                return new DraftProblem(DraftProblemKind.IGNORED_FAKE_DEPENDENCY);
            }
            int same = 0;
            for (DependencyDraft other : entry) if (other.key.equals(dependency.key)) same++;
            return same > 1 ? new DraftProblem(DraftProblemKind.DUPLICATE_DEPENDENCY) : null;
        }
        // A name without '/' stands for a repository of LiteLDev (prot/lip.toml.5.scd, "Keys").
        String key = SourceChecks.expandShort(dependency.key);
        String reason = PackageFileParser.checkDependencyKey(key);
        if (reason != null) return new DraftProblem(DraftProblemKind.NOT_DEPENDENCY_KEY, reason);
        // Keys are compared as package ids are: ignoring ASCII case, each as it stands for; bds is minecraft.
        key = PackageFileParser.canonicalGameDependency(key);
        int same = 0;
        for (DependencyDraft other : entry) {
            if (!PackageFileParser.isFakeDependency(other.key) && equalsAsciiIgnoreCase(
                    PackageFileParser.canonicalGameDependency(SourceChecks.expandShort(other.key)), key)) {
                same++;
            }
        }
        return same > 1 ? new DraftProblem(DraftProblemKind.DUPLICATE_DEPENDENCY) : null;
    }

    static boolean equalsAsciiIgnoreCase(String a, String b) {
        if (a.length() != b.length()) return false;
        for (int i = 0; i < a.length(); i++) {
            char x = a.charAt(i), y = b.charAt(i);
            if (x >= 'A' && x <= 'Z') x += 'a' - 'A';
            if (y >= 'A' && y <= 'Z') y += 'a' - 'A';
            if (x != y) return false;
        }
        return true;
    }

    /**
     * The range of a dependency: "*" for a defined fake dependency, anything for one that lip ignores, otherwise a
     * range.
     */
    public static DraftProblem dependencyRange(DependencyDraft dependency) {
        if (PackageFileParser.isDefinedFakeDependency(dependency.key)) {
            return dependency.range.equals(PackageFileParser.MODPACK_RANGE) ? null
                    : new DraftProblem(DraftProblemKind.NOT_FAKE_DEPENDENCY_RANGE);
        }
        if (PackageFileParser.isFakeDependency(dependency.key)) return null;
        return range(dependency.range);
    }

    public static DraftProblem range(String range) {
        if (range.isEmpty()) return new DraftProblem(DraftProblemKind.REQUIRED);
        if (isTemplate(range) || SemVerCore.Range.parse(range) != null) return null;
        return new DraftProblem(DraftProblemKind.NOT_RANGE);
    }

    public static DraftProblem assetType(String type) {
        return AssetDraft.TYPES.contains(type) || isTemplate(type) ? null
                : new DraftProblem(DraftProblemKind.NOT_ASSET_TYPE);
    }

    /**
     * The URLs of an asset as a whole: whether it has one when it needs one. An embedded asset, one with a src
     * (prot/lip.toml.5.scd, "Keys"), needs none.
     */
    public static DraftProblem urls(AssetDraft asset) {
        boolean any = false;
        for (String url : asset.urls) any |= !url.isEmpty();
        boolean embedded = asset.src != null && !asset.src.isEmpty() && !asset.type.equals("zip");
        return !asset.type.equals("self") && AssetDraft.TYPES.contains(asset.type) && !any && !embedded
                ? new DraftProblem(DraftProblemKind.URLS_REQUIRED) : null;
    }

    public static DraftProblem url(String url) {
        return url.isEmpty() || isTemplate(url) || url.startsWith("https://") ? null
                : new DraftProblem(DraftProblemKind.NOT_HTTPS_URL);
    }

    /**
     * The type of an asset among the assets of its entry: at most one is "mcmod", unless the entry is that of a modpack
     * (prot/lip.toml.5.scd, "Keys").
     */
    public static DraftProblem mcmod(AssetDraft asset, List<AssetDraft> entry, boolean modpack) {
        if (modpack || !asset.type.equals("mcmod")) return null;
        for (AssetDraft other : entry) {
            if (other == asset) break;
            if (other.type.equals("mcmod")) return new DraftProblem(DraftProblemKind.SECOND_MCMOD);
        }
        return null;
    }

    /** {@link #mcmod(AssetDraft, List, boolean)} of an entry that is not that of a modpack. */
    public static DraftProblem mcmod(AssetDraft asset, List<AssetDraft> entry) {
        return mcmod(asset, entry, false);
    }

    /** Place in an asset of its type. */
    public static DraftProblem placeAllowed(AssetDraft asset) {
        return !AssetDraft.allowsPlace(asset.type) && !asset.place.isEmpty()
                ? new DraftProblem(DraftProblemKind.PLACE_NOT_ALLOWED) : null;
    }

    /** The src of a member of place (prot/lip.toml.5.scd, "Places"). */
    public static DraftProblem src(PlaceDraft place) {
        if (isTemplate(place.src)) return null;
        String rule = pathRule(place.src);
        if (rule != null) return new DraftProblem(DraftProblemKind.NOT_PATH, rule);
        if (Glob.hasMeta(place.src)) {
            String reason = Glob.check(place.src);
            if (reason != null) return new DraftProblem(DraftProblemKind.NOT_GLOB, reason);
        }
        return null;
    }

    /** The dest of a member of place, which depends on the form of its src. */
    public static DraftProblem dest(PlaceDraft place) {
        if (isTemplate(place.dest) || isTemplate(place.src)) return null;
        String rule = pathRule(place.dest);
        if (rule != null) return new DraftProblem(DraftProblemKind.NOT_PATH, rule);
        boolean directory = place.dest.isEmpty() || place.dest.endsWith("/");
        boolean directorySrc = Glob.hasMeta(place.src) || place.src.isEmpty() || place.src.endsWith("/");
        return directorySrc && !directory ? new DraftProblem(DraftProblemKind.DEST_MUST_BE_DIRECTORY)
                : !directorySrc && directory ? new DraftProblem(DraftProblemKind.DEST_MUST_BE_FILE) : null;
    }

    /** A glob of preserve or purge (prot/lip.toml.5.scd, "Globs"). An empty one is left out. */
    public static DraftProblem glob(String glob) {
        if (glob.isEmpty() || isTemplate(glob)) return null;
        String reason = Glob.check(glob);
        return reason == null ? null : new DraftProblem(DraftProblemKind.NOT_GLOB, reason);
    }

    /** The rule of "Places" that a src or a dest breaks, or null. */
    private static String pathRule(String path) {
        if (path.startsWith("/")) return "/…";
        if (path.length() >= 2 && path.charAt(1) == ':'
                && (path.charAt(0) >= 'A' && path.charAt(0) <= 'Z' || path.charAt(0) >= 'a' && path.charAt(0) <= 'z')) {
            return "C:";
        }
        if (path.contains("//")) return "//";
        if (path.indexOf('\\') >= 0) return "\\";
        if (Arrays.asList(path.split("/", -1)).contains("..")) return "..";
        return null;
    }

    /** Whether any check above finds a problem in a draft that is to be saved. */
    public static boolean hasProblems(PackageDraft draft) {
        if (id(draft.id) != null || version(draft.version) != null || logo(draft.logo) != null) return true;
        if (draft.variants.isEmpty()) return true;
        List<String> names = new ArrayList<>();
        for (VariantDraft v : draft.variants) names.add(v.name);
        for (VariantDraft variant : draft.variants) {
            if (variantName(variant.name, names) != null || variant.entries.isEmpty()) return true;
            for (EntryDraft entry : variant.entries) {
                if (side(entry.side) != null || platform(entry, variant.entries) != null) return true;
                for (DependencyDraft d : entry.dependencies) {
                    DraftProblem key = dependencyKey(d, entry.dependencies);
                    if (key != null && key.kind != DraftProblemKind.IGNORED_FAKE_DEPENDENCY
                            || dependencyRange(d) != null) {
                        return true;
                    }
                }
                for (String g : entry.preserve) if (glob(g) != null) return true;
                for (String g : entry.purge) if (glob(g) != null) return true;
                boolean modpack = false;
                for (DependencyDraft d : entry.dependencies) modpack |= d.key.equals(PackageFileParser.MODPACK_KEY);
                for (AssetDraft asset : entry.assets) {
                    if (assetType(asset.type) != null || urls(asset) != null || mcmod(asset, entry.assets, modpack) != null
                            || placeAllowed(asset) != null) {
                        return true;
                    }
                    for (String u : asset.urls) if (url(u) != null) return true;
                    for (PlaceDraft p : asset.place) if (src(p) != null || dest(p) != null) return true;
                }
            }
        }
        return false;
    }

    /**
     * Why the package file as written is not valid, with its templates rendered ({@link PackageFileParser}), as lip
     * says it; null when it is valid.
     */
    public static String document(JsonObject written) {
        try {
            PackageFileParser.parse(PackageTemplates.renderDocument(written));
            return null;
        } catch (IllegalArgumentException e) {
            return e.getMessage();
        }
    }
}
