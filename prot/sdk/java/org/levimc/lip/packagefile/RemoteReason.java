// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/** What a check of a dependency found. */
public enum RemoteReason {
    /** The highest version in the range is the detail. */
    NEWEST_IN_RANGE,

    /** No version is in the range; the detail is the highest version, when there is one. */
    NO_VERSION_IN_RANGE,

    /** The package has no version, or no repository: it cannot be found. */
    NOT_FOUND,

    /** The package has no variant named by the detail. */
    NO_VARIANT,

    /** The check could not be made; the detail says why. */
    CANNOT_CHECK,;
}
