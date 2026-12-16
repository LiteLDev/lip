// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

/**
 * Legacy client variants (prot/lip-catalog.7.scd, "Legacy client variants"). A release read from a tooth.json (format 3 and
 * older) keeps its server build in the variant "" and its client build in "client", or in "client_&lt;y&gt;" next to
 * "&lt;y&gt;"; a release read from a lip.toml (format 4) has both builds in "" (or "&lt;y&gt;"). The catalogue folds
 * them, so its files show both kinds of release alike, and the SDK reads them as they are. Installing such a release,
 * a launcher asks for its legacy client variant ({@link #installVariant}); the SDK never shows one
 * ({@link #displayIdentity}).
 */
public final class LegacyVariants {
    private LegacyVariants() { throw new UnsupportedOperationException(); }

    /** The variant a launcher asks for ({@link #installVariant}). */
    public static final class Request {
        private Request() { throw new UnsupportedOperationException(); }

        /** The variant to ask the package engine for. */
        public String variant() { throw new UnsupportedOperationException(); }

        /** Whether to ask for the variant installed instead when the release has no variant {@link #variant}. */
        public boolean fallback() { throw new UnsupportedOperationException(); }
    }

    /** The domain prefix of launcher-defined internal content packages, never shown in UI text. */
    public static final String INTERNAL_PREFIX = "levimc.internal/";

    /**
     * The variant a legacy client variant stands for ("client" to "", "client_lua" to "lua": "client_" followed by
     * any non-empty text); null for any other name.
     */
    public static String base(String name) { throw new UnsupportedOperationException(); }

    /** A variant name as the UI shows it: a legacy client variant as its base. */
    public static String foldName(String name) { throw new UnsupportedOperationException(); }

    /** Whether two variant names are the same variant once legacy client variants are folded. */
    public static boolean same(String a, String b) { throw new UnsupportedOperationException(); }

    /** The legacy client variant of a variant ("" to "client", "lua" to "client_lua"). */
    public static String legacy(String variant) { throw new UnsupportedOperationException(); }

    /**
     * An identity or dependency key ("&lt;id&gt;[#&lt;variant&gt;]") as the UI shows it: "&lt;id&gt;#client" as
     * "&lt;id&gt;", "&lt;id&gt;#client_&lt;y&gt;" as "&lt;id&gt;#&lt;y&gt;", and a content package without
     * "levimc.internal/" ("mcpack/&lt;uuid&gt;"). The identity itself is never rewritten.
     */
    public static String displayIdentity(String identity) { throw new UnsupportedOperationException(); }

    /** A message as the UI shows it: every "levimc.internal/" left out (the ids of content packages). */
    public static String displayText(String message) { throw new UnsupportedOperationException(); }

    /**
     * The variant a launcher asks for when it installs {@code variant} of the version {@code version} of the file of
     * the catalogue d (prot/lip-catalog.7.scd, "Legacy client variants"): for a version that is not of format 4, its legacy
     * client variant ({@link #legacy}), falling back to {@code variant} when the release has no such variant; unless
     * the {@code variants} of that version has a variant of that name, or {@code variant} is itself a legacy client
     * variant. A version that d does not have (or no d) is asked for as named, and so is one of format 4.
     */
    public static Request installVariant(CatalogModels.Detail d, String version, String variant) { throw new UnsupportedOperationException(); }
}
