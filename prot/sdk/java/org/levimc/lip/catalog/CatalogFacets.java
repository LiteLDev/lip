// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Locale;

/**
 * Tags and licenses as the levimc.org listing shows and filters them (its
 * mods/src/data/featured-tags.ts and licenses.ts, which launchers mirror).
 */
public final class CatalogFacets {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    private CatalogFacets() { throw new UnsupportedOperationException(); }

    /** A featured tag: the filter value of its group, the tags that count as it, and its names (en, zh-CN, zh-Hant). */
    public static final class Featured {
        private Featured() { throw new UnsupportedOperationException(); }

        public String id() { throw new UnsupportedOperationException(); }

        /** The name in locale: zh-Hant for Traditional Chinese, zh-CN for other Chinese, else English. */
        public String label(Locale locale) { throw new UnsupportedOperationException(); }
    }

    /** In the order filters and cards list them. */
    public static final List<Featured> FEATURED;

    /** Lower case, without a "category:" prefix. */
    public static String normalizeTag(String tag) { throw new UnsupportedOperationException(); }

    /** The tags shown: normalised, hidden ones dropped, each once, in the manifest's order. */
    public static List<String> visibleTags(List<String> tags) { throw new UnsupportedOperationException(); }

    /** The featured tag with this id, or that tag is an alias of; null when none. */
    public static Featured featured(String tag) { throw new UnsupportedOperationException(); }

    /** The value a tag filters by: its featured group's id, else the normalised tag; null for a hidden one. */
    public static String tagKey(String tag) { throw new UnsupportedOperationException(); }

    public static List<String> tagKeys(List<String> tags) { throw new UnsupportedOperationException(); }

    /** A package's featured tags, in the table's order. */
    public static List<Featured> featuredTagsOf(List<String> tags) { throw new UnsupportedOperationException(); }

    /** The visible tags that put a package under f (shown in grey after its name: "Teleport  tp waystones"). */
    public static List<String> rawTagsOf(Featured f, List<String> tags) { throw new UnsupportedOperationException(); }

    /** A package's visible tags in no featured group, in the manifest's order. */
    public static List<String> plainTagsOf(List<String> tags) { throw new UnsupportedOperationException(); }

    public static final String PERMISSIVE = "permissive";

    public static final String WEAK_COPYLEFT = "weak-copyleft";

    public static final String COPYLEFT = "copyleft";

    public static final String OTHER = "other";

    public static final String NONE = "none";

    /** In the order filters list them. */
    public static final List<String> FAMILIES;

    /** The family of an SPDX id (any case); "none" without one. */
    public static String licenseFamily(String spdx) { throw new UnsupportedOperationException(); }

    /** A package's license as the listing shows it: the override for its repository, else the SPDX id given. */
    public static String licenseOf(String id, String license) { throw new UnsupportedOperationException(); }
}
