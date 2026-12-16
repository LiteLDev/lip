// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.curseforge;

import java.util.List;

/**
 * A project of CurseForge as a browsing list shows it ({@link CurseForgeFeed}), installable as the package
 * {@link #id} (prot/lip-package.7.scd, "CurseForge"). Immutable.
 */
public final class CurseForgeProject {
    private CurseForgeProject() { throw new UnsupportedOperationException(); }

    /** The package id, {@code curseforge.com/<project>}. */
    public final String id;

    public final String name;

    /** Its summary; "" when none. */
    public final String summary;

    /** The name of its first author; "" when none. */
    public final String owner;

    /** The slugs of its categories, each once. */
    public final List<String> tags;

    /** The versions of the game, a.b.c, of its latest installable files ({@link CurseForgeCatalog#gameVersion}), the highest first. */
    public final List<String> gameVersions;

    /** How many times it was downloaded; null when CurseForge does not say. */
    public final Long downloads;

    /** When it was last modified, as CurseForge writes it; "" when unknown. */
    public final String updated;

    /** When it was created, as CurseForge writes it; "" when unknown. */
    public final String created;

    /** Its page, an https:// URL; "" when none. */
    public final String url;
}
