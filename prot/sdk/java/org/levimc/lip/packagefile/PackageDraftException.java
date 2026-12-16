// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/**
 * A {@code lip.toml} that cannot be edited as a {@link PackageDraft}: a key of prot/lip.toml.5.scd holds a value of
 * another type than the one it must have, which the editor has no field for, or the file is of another format.
 */
public final class PackageDraftException extends IllegalArgumentException {
    private PackageDraftException() { throw new UnsupportedOperationException(); }
}
