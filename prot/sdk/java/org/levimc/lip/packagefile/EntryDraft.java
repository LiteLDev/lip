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

/** An entry of a variant of a {@link PackageDraft} (prot/lip.toml.5.scd, "Keys"). */
public final class EntryDraft {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    /** The names of the hooks, in the order of prot/lip.toml.5.scd. */
    public static final List<String> HOOK_NAMES;

    public String side = "server";

    public String platform = "win-x64";

    public List<DependencyDraft> dependencies = new ArrayList<>();

    public List<AssetDraft> assets = new ArrayList<>();

    public List<String> preserve = new ArrayList<>();

    public List<String> purge = new ArrayList<>();

    public List<String> preInstall = new ArrayList<>();

    public List<String> postInstall = new ArrayList<>();

    public List<String> preUninstall = new ArrayList<>();

    public List<String> postUninstall = new ArrayList<>();

    /** The entry as it was read, whose other keys {@link PackageDraft#toJson} keeps; null for a new entry. */
    public JsonObject source;

    public EntryDraft() { throw new UnsupportedOperationException(); }

    /** The commands of a hook, by its index in {@link #HOOK_NAMES}. */
    public List<String> hook(int index) { throw new UnsupportedOperationException(); }
}
