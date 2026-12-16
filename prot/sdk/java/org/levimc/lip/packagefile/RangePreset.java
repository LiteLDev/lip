// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/**
 * The ranges that the editor offers for a dependency on a version that the user chose, each a range
 * (prot/lip-package.7.scd, "Terms").
 */
public enum RangePreset {
    /**
     * Every version from the one chosen up to the next minor version: its patch versions that are not lower than it,
     * as ~ means: ~1.4.2. What the editor recommends.
     */
    PATCH,

    /** Every version from the one chosen up to the next major version, as ^ means: ^1.4.2. */
    MINOR,

    /** The version chosen or any higher one: >=1.4.2. */
    AT_LEAST,

    /** The version chosen only: 1.4.2. */
    EXACT,

    /** Any version: *. */
    ANY,;
}
