// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

import java.io.File;

import org.levimc.lip.LipException;

/** The operations of the module sources (prot/lip-sdk.3.scd, "sources"): archives and git repositories. */
public final class Sources {
    private Sources() { throw new UnsupportedOperationException(); }

    /**
     * The directory archive at {@code path}: its regular files, in ordinal order; links and special files are left
     * out. Fails with {@code ERR_PKG_OPERATION_FAILED} when it cannot be read.
     */
    public static ArchiveSource directory(File path) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The ZIP archive at {@code path}, in entry order; close it when done. Fails with
     * {@code ERR_PKG_OPERATION_FAILED} when it cannot be read or is not a valid ZIP archive.
     */
    public static ArchiveSource zip(File path) throws LipException { throw new UnsupportedOperationException(); }
}
