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
 * A project of CurseForge as its page shows it ({@link CurseForgeCatalog#detail}): the versions of its packages
 * (prot/lip-package.7.scd, "CurseForge"), the highest first, and its description as text. Immutable.
 */
public final class CurseForgeDetail {
    private CurseForgeDetail() { throw new UnsupportedOperationException(); }

    /** The package id, {@code curseforge.com/<project>}. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The versions of its packages, one for each installable file, from the highest to the lowest. */
    public List<String> versions() { throw new UnsupportedOperationException(); }

    /** The newest version that is not a prerelease, else the newest; null when it has none. */
    public String latest() { throw new UnsupportedOperationException(); }

    /** Its description as plain text; null when it has none that can be read. */
    public String readme() { throw new UnsupportedOperationException(); }
}
