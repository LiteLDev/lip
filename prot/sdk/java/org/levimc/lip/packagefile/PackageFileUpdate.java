// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/**
 * What the editor writes to {@code lip.toml} ({@link PackageFileStore#update}): the text, whether it keeps the text of
 * the file that was read, its comments among it, where the values did not change, and whether it changed anything.
 */
public final class PackageFileUpdate {
    public final String text;

    public final boolean keepsText;

    public final boolean changed;

    public PackageFileUpdate(String text, boolean keepsText, boolean changed) { throw new UnsupportedOperationException(); }
}
