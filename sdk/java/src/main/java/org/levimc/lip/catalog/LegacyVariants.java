package org.levimc.lip.catalog;

import java.util.Locale;
import java.util.regex.Pattern;

/**
 * Legacy client variants (lip-catalog(7), "Legacy client variants"). A release read from a tooth.json (format 3 and
 * older) keeps its server build in the variant "" and its client build in "client", or in "client_&lt;y&gt;" next to
 * "&lt;y&gt;"; a release read from a lip.toml (format 4) has both builds in "" (or "&lt;y&gt;"). The catalogue folds
 * them, so its files show both kinds of release alike, and the SDK reads them as they are. Installing such a release,
 * a launcher asks for its legacy client variant ({@link #installVariant}); the SDK never shows one
 * ({@link #displayIdentity}).
 */
public final class LegacyVariants {
    /** The domain prefix of launcher-defined internal content packages, never shown in UI text. */
    public static final String INTERNAL_PREFIX = "levimc.internal/";

    private LegacyVariants() {
    }

    static final String CLIENT = "client";
    /** The "format" of a version read from a lip.toml, which has no legacy client variants. */
    private static final int TOML_FORMAT = 4;

    /**
     * The variant a legacy client variant stands for ("client" to "", "client_lua" to "lua": "client_" followed by
     * any non-empty text); null for any other name.
     */
    public static String base(String name) {
        if (name == null) return null;
        if (name.equals(CLIENT)) return "";
        if (name.startsWith(CLIENT + "_") && name.length() > CLIENT.length() + 1) {
            return name.substring(CLIENT.length() + 1);
        }
        return null;
    }

    /** A variant name as the UI shows it: a legacy client variant as its base. */
    public static String foldName(String name) {
        String b = base(name);
        return b != null ? b : name == null ? "" : name;
    }

    /** Whether two variant names are the same variant once legacy client variants are folded. */
    public static boolean same(String a, String b) {
        return foldName(a == null ? "" : a.trim()).equalsIgnoreCase(foldName(b == null ? "" : b.trim()));
    }

    /** The legacy client variant of a variant ("" to "client", "lua" to "client_lua"). */
    public static String legacy(String variant) {
        return variant == null || variant.isEmpty() ? CLIENT : CLIENT + "_" + variant;
    }

    /** The prefix of internal content packages, which UIs never show. */
    private static final Pattern INTERNAL = Pattern.compile(Pattern.quote(INTERNAL_PREFIX), Pattern.CASE_INSENSITIVE);

    private static boolean isInternal(String id) {
        return id != null && id.trim().toLowerCase(Locale.ROOT).startsWith(INTERNAL_PREFIX);
    }

    /**
     * An identity or dependency key ("&lt;id&gt;[#&lt;variant&gt;]") as the UI shows it: "&lt;id&gt;#client" as
     * "&lt;id&gt;", "&lt;id&gt;#client_&lt;y&gt;" as "&lt;id&gt;#&lt;y&gt;", and a content package without
     * "levimc.internal/" ("mcpack/&lt;uuid&gt;"). The identity itself is never rewritten.
     */
    public static String displayIdentity(String identity) {
        if (identity == null) return "";
        if (isInternal(identity)) identity = identity.trim().substring(INTERNAL_PREFIX.length());
        int hash = identity.indexOf('#');
        if (hash < 0) return identity;
        String b = base(identity.substring(hash + 1));
        if (b == null) return identity;
        return b.isEmpty() ? identity.substring(0, hash) : identity.substring(0, hash + 1) + b;
    }

    /** A message as the UI shows it: every "levimc.internal/" left out (the ids of content packages). */
    public static String displayText(String message) {
        return message == null ? null : INTERNAL.matcher(message).replaceAll("");
    }

    /** The variant a launcher asks for ({@link #installVariant}). */
    public static final class Request {
        final String variant;
        /** The variant to ask the package engine for. */
        public String variant() {
            return variant;
        }
        final boolean fallback;
        /** Whether to ask for the variant installed instead when the release has no variant {@link #variant}. */
        public boolean fallback() {
            return fallback;
        }

        Request(String variant, boolean fallback) {
            this.variant = variant;
            this.fallback = fallback;
        }

        @Override
        public String toString() {
            return "Request{" + variant + (fallback ? ", fallback" : "") + "}";
        }
    }

    /**
     * The variant a launcher asks for when it installs {@code variant} of the version {@code version} of the file of
     * the catalogue d (lip-catalog(7), "Legacy client variants"): for a version that is not of format 4, its legacy
     * client variant ({@link #legacy}), falling back to {@code variant} when the release has no such variant; unless
     * the {@code variants} of that version has a variant of that name, or {@code variant} is itself a legacy client
     * variant. A version that d does not have (or no d) is asked for as named, and so is one of format 4.
     */
    public static Request installVariant(CatalogModels.Detail d, String version, String variant) {
        String v = variant == null ? "" : variant;
        String want = CatalogModels.Versions.normalizeSemverInput(version);
        if (base(v) != null || d == null || want.isEmpty()) return new Request(v, false);
        String legacy = legacy(v);
        for (CatalogModels.Detail.Version x : CatalogModels.Detail.list(d.versions)) {
            if (x == null || !CatalogModels.Versions.normalizeSemverInput(x.version).equalsIgnoreCase(want)) continue;
            if (x.format != null && x.format == TOML_FORMAT) return new Request(v, false);
            // A legacy client variant that the catalogue kept is a variant of its own.
            if (x.variants != null && x.variants.containsKey(legacy)) return new Request(v, false);
            return new Request(legacy, true);
        }
        return new Request(v, false);
    }
}
