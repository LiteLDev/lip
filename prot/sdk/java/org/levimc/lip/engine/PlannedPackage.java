// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import org.levimc.lip.versions.GameVersion;

/** One change of an operation (prot/lip-sdk.3.scd, {@code PlannedPackage}). */
public final class PlannedPackage {
    private PlannedPackage() { throw new UnsupportedOperationException(); }

    /** The package is installed; it was not before. */
    public static final String INSTALL = "install";

    /** The package is uninstalled. */
    public static final String UNINSTALL = "uninstall";

    /**
     * The installed package is installed again: another version, commit or source of the same identity, or its
     * content restored from its local source.
     */
    public static final String REPLACE = "replace";

    /** Only whether the package is explicitly installed changes. */
    public static final String MARK = "mark";

    /** The identity: of the package, or of the game ({@code github.com/LiteLDev/minecraft}). */
    public String identity() { throw new UnsupportedOperationException(); }

    /** The version it is installed at, or that is uninstalled. */
    public String version() { throw new UnsupportedOperationException(); }

    /** One of {@link #INSTALL}, {@link #UNINSTALL}, {@link #REPLACE} and {@link #MARK}. */
    public String action() { throw new UnsupportedOperationException(); }

    /** Whether its package file is read from a tooth.json (prot/lip-compatibility.7.scd). */
    public boolean fromToothJson() { throw new UnsupportedOperationException(); }

    /** For the game, the game installed or upgraded (null when its version is that of no build); null for a package. */
    public GameVersion game() { throw new UnsupportedOperationException(); }
}
