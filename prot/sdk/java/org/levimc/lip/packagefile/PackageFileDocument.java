// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/**
 * A package file read and validated, its templates rendered (prot/lip.toml.5.scd): the data type {@code PackageFile}
 * of prot/lip-sdk.3.scd, "Module names". Members that the protocol does not describe are kept, and
 * {@link #serialize} writes them back. Immutable.
 */
public final class PackageFileDocument {
    private PackageFileDocument() { throw new UnsupportedOperationException(); }

    /** 4. */
    public int format() { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    /** Null when the file has no {@code info}. */
    public Info info() { throw new UnsupportedOperationException(); }

    /** The variants, in the order of the file. */
    public List<VariantEntries> variants() { throw new UnsupportedOperationException(); }

    /** The package file as TOML (prot/lip-protocol.7.scd, "Files"), with every member it was read with. */
    public byte[] serialize() { throw new UnsupportedOperationException(); }

    /**
     * The entry of the variant ("" for the default one) for the environment (side, platform), or null when it has
     * none (prot/lip-package.7.scd, "Resolution", step 2).
     */
    public Entry selectEntry(String variant, String side, String platform) { throw new UnsupportedOperationException(); }
}
