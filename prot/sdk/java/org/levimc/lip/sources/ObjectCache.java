// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

/**
 * What a git remote client read of immutable objects: the file lists of commits and the contents of blobs, by
 * repository and object id. An object id names its content, which the client checks as it reads a pack, so what is
 * kept is what the remote would send again. It is bounded by an estimate of the memory it takes; the entries used
 * least recently are dropped first. The tags and branches of a repository are not objects and are not kept: each
 * operation reads them again.
 * <p>
 * It is safe for concurrent use.
 */
public final class ObjectCache {
    /** The bound of {@link #ObjectCache()}: 64 MiB. */
    public static final long DEFAULT_MAX_BYTES = 67108864L;

    /** Blobs larger than this are not kept, so that one large file does not push out everything else. */
    public static final int MAX_BLOB_BYTES = 4194304;

    /** A cache bounded by {@link #DEFAULT_MAX_BYTES}. */
    public ObjectCache() { throw new UnsupportedOperationException(); }

    /** A cache bounded by {@code maxBytes}. */
    public ObjectCache(long maxBytes) { throw new UnsupportedOperationException(); }

    /** The cache of the clients of this process that are given none. */
    public static ObjectCache shared() { throw new UnsupportedOperationException(); }
}
