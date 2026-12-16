// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.util.ArrayList;
import java.util.List;

/** An asset of an {@link EntryDraft}. */
public final class AssetDraft {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    /** The types of assets, in the order of prot/lip.toml.5.scd. */
    public static final List<String> TYPES;

    /** Whether an asset of the type may have place: "self" and "zip". */
    public static boolean allowsPlace(String type) { throw new UnsupportedOperationException(); }

    public String type = "self";

    public List<String> urls = new ArrayList<>();

    public List<PlaceDraft> place = new ArrayList<>();

    /**
     * The src of an embedded asset (prot/lip.toml.5.scd, "Keys"): the file of the archive of the package that the
     * asset is; null when the asset has none.
     */
    public String src;

    /** The asset as it was read; null for a new one. */
    public JsonObject source;

    public AssetDraft() { throw new UnsupportedOperationException(); }
}
