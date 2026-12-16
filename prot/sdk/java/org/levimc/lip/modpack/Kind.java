// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

/** What an item of a plan is (prot/lip-sdk.3.scd, "modpack"). */
public enum Kind {
    /** A mod folder that no package installed, or a mod imported as its content package. */
    MOD,
    /** A behaviour pack (or an add-on with one) that no package installed. */
    BEHAVIOR_PACK,
    /** A resource pack (or an add-on with one and no behaviour pack) that no package installed. */
    RESOURCE_PACK,
    /** A skin pack (or an add-on of skin packs only) that no package installed. */
    SKIN_PACK,
    /** A world that no package installed. */
    WORLD,
    /** The configuration files of a mod. */
    CONFIG,
    /** The files of a package installed from a local file or URL. */
    FILE;

    /** Its name in prot/lip-sdk.3.scd, such as {@code behaviorPack}; the prefix of the ids of its items. */
    public String value() { throw new UnsupportedOperationException(); }
}
