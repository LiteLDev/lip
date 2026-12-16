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
    public String id() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    /** Its summary; "" when none. */
    public String summary() { throw new UnsupportedOperationException(); }

    /** The name of its first author; "" when none. */
    public String owner() { throw new UnsupportedOperationException(); }

    /** The slugs of its categories, each once. */
    public List<String> tags() { throw new UnsupportedOperationException(); }

    /** The versions of the game, a.b.c, of its latest installable files ({@link CurseForgeCatalog#gameVersion}), the highest first. */
    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    /** How many times it was downloaded; null when CurseForge does not say. */
    public Long downloads() { throw new UnsupportedOperationException(); }

    /** When it was last modified, as CurseForge writes it; "" when unknown. */
    public String updated() { throw new UnsupportedOperationException(); }

    /** When it was created, as CurseForge writes it; "" when unknown. */
    public String created() { throw new UnsupportedOperationException(); }

    /** Its page, an https:// URL; "" when none. */
    public String url() { throw new UnsupportedOperationException(); }
}
