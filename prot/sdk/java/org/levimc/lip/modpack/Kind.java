// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modpack;

/** Kind of a {@link ModpackItem} (prot/lip-sdk.3.scd, "modpack"). */
public enum Kind {
    DEPENDENCY,
    MOD,
    BEHAVIOR_PACK,
    RESOURCE_PACK,
    SKIN_PACK,
    WORLD,
    CONFIG,
    FILE;
}
