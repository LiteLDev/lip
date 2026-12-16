// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

import java.util.List;

/** One thing an export can share (prot/lip-sdk.3.scd, "modpack": {@code ModpackItem}). */
public final class ModpackItem {
    private ModpackItem() { throw new UnsupportedOperationException(); }

    /** Identifies it in a selection, e.g. "world:abc=". */
    public String id() { throw new UnsupportedOperationException(); }

    public Kind kind() { throw new UnsupportedOperationException(); }

    /** What to show: the package identity, the world or pack name, the mod folder. */
    public String name() { throw new UnsupportedOperationException(); }

    /** The version of a pack, mod or package of files; the folder of a world. */
    public String detail() { throw new UnsupportedOperationException(); }

    long size;

    /** The bytes it puts into the archive. */
    public long size() { throw new UnsupportedOperationException(); }

    /** For configuration, the item or {@link ModpackDependency} whose leaving out leaves it out too; else null. */
    public String owner() { throw new UnsupportedOperationException(); }

    /** Workspace-relative files it puts under files/ or config/mcmod/; empty for embedded content. */
    public List<String> files() { throw new UnsupportedOperationException(); }

    /**
     * Whether it cannot be left out: false for every item, since what a modpack must hold is a required
     * {@link ModpackDependency}.
     */
    public boolean required() { throw new UnsupportedOperationException(); }

    /** The .mcworld, .mcpack, .mcaddon or .mcmod path in the archive. */
    String archivePath;
    /** The asset type it is embedded as (mcmod, mcpack, mcaddon or mcworld); null for files and configuration. */
    String asset;
}
