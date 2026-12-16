// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.util.List;

/**
 * The checks of the values of a {@link PackageDraft} that need no network, each as prot/lip.toml.5.scd and
 * prot/lip.schema.toml state it: null when the value is valid. A value that holds a template ({@code {{ … }}}) is
 * checked once it is rendered, by {@link #document}.
 */
public final class PackageDraftChecks {
    private PackageDraftChecks() { throw new UnsupportedOperationException(); }

    /** Whether a text holds a template, which only the rendered package file can be checked for. */
    public static boolean isTemplate(String text) { throw new UnsupportedOperationException(); }

    public static DraftProblem id(String id) { throw new UnsupportedOperationException(); }

    public static DraftProblem version(String version) { throw new UnsupportedOperationException(); }

    public static DraftProblem logo(String logo) { throw new UnsupportedOperationException(); }

    /** The name of a variant, among the names of every variant of the draft. */
    public static DraftProblem variantName(String name, List<String> all) { throw new UnsupportedOperationException(); }

    public static DraftProblem side(String side) { throw new UnsupportedOperationException(); }

    /** The platform of an entry, among the entries of its variant. */
    public static DraftProblem platform(EntryDraft entry, List<EntryDraft> variant) { throw new UnsupportedOperationException(); }

    /** The key of a dependency, among the dependencies of its entry. */
    public static DraftProblem dependencyKey(DependencyDraft dependency, List<DependencyDraft> entry) { throw new UnsupportedOperationException(); }

    /**
     * The range of a dependency: "*" for a defined fake dependency, anything for one that lip ignores, otherwise a
     * range.
     */
    public static DraftProblem dependencyRange(DependencyDraft dependency) { throw new UnsupportedOperationException(); }

    public static DraftProblem range(String range) { throw new UnsupportedOperationException(); }

    public static DraftProblem assetType(String type) { throw new UnsupportedOperationException(); }

    /**
     * The URLs of an asset as a whole: whether it has one when it needs one. An embedded asset, one with a src
     * (prot/lip.toml.5.scd, "Keys"), needs none.
     */
    public static DraftProblem urls(AssetDraft asset) { throw new UnsupportedOperationException(); }

    public static DraftProblem url(String url) { throw new UnsupportedOperationException(); }

    /**
     * The type of an asset among the assets of its entry: at most one is "mcmod", unless the entry is that of a modpack
     * (prot/lip.toml.5.scd, "Keys").
     */
    public static DraftProblem mcmod(AssetDraft asset, List<AssetDraft> entry, boolean modpack) { throw new UnsupportedOperationException(); }

    /** {@link #mcmod(AssetDraft, List, boolean)} of an entry that is not that of a modpack. */
    public static DraftProblem mcmod(AssetDraft asset, List<AssetDraft> entry) { throw new UnsupportedOperationException(); }

    /** Place in an asset of its type. */
    public static DraftProblem placeAllowed(AssetDraft asset) { throw new UnsupportedOperationException(); }

    /** The src of a member of place (prot/lip.toml.5.scd, "Places"). */
    public static DraftProblem src(PlaceDraft place) { throw new UnsupportedOperationException(); }

    /** The dest of a member of place, which depends on the form of its src. */
    public static DraftProblem dest(PlaceDraft place) { throw new UnsupportedOperationException(); }

    /** A glob of preserve or purge (prot/lip.toml.5.scd, "Globs"). An empty one is left out. */
    public static DraftProblem glob(String glob) { throw new UnsupportedOperationException(); }

    /** Whether any check above finds a problem in a draft that is to be saved. */
    public static boolean hasProblems(PackageDraft draft) { throw new UnsupportedOperationException(); }

    /**
     * Why the package file as written is not valid, with its templates rendered ({@link PackageFileParser}), as lip
     * says it; null when it is valid.
     */
    public static String document(JsonObject written) { throw new UnsupportedOperationException(); }
}
