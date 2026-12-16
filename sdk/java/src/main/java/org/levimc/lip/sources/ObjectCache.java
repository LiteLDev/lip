package org.levimc.lip.sources;

import java.util.Collections;
import java.util.Iterator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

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
    public static final long DEFAULT_MAX_BYTES = 64L * 1024 * 1024;
    /** Blobs larger than this are not kept, so that one large file does not push out everything else. */
    public static final int MAX_BLOB_BYTES = 4 * 1024 * 1024;

    private static final ObjectCache SHARED = new ObjectCache();

    private final long maxBytes;
    private final LinkedHashMap<String, Object> entries = new LinkedHashMap<>(16, 0.75f, true);
    private long bytes;

    /** A cache bounded by {@link #DEFAULT_MAX_BYTES}. */
    public ObjectCache() {
        this(DEFAULT_MAX_BYTES);
    }

    /** A cache bounded by {@code maxBytes}. */
    public ObjectCache(long maxBytes) {
        this.maxBytes = maxBytes;
    }

    /** The cache of the clients of this process that are given none. */
    public static ObjectCache shared() {
        return SHARED;
    }

    private static String key(String repo, String kind, String id) {
        return repo + "\n" + kind + "\n" + id;
    }

    synchronized List<GitRemoteClient.TreeEntry> tree(String repo, String commitish) {
        @SuppressWarnings("unchecked")
        List<GitRemoteClient.TreeEntry> t = (List<GitRemoteClient.TreeEntry>) entries.get(key(repo, "tree", commitish));
        return t;
    }

    synchronized void putTree(String repo, String commitish, List<GitRemoteClient.TreeEntry> tree) {
        long size = 64;
        for (GitRemoteClient.TreeEntry e : tree) size += 2L * e.path().length() + 96;
        put(key(repo, "tree", commitish), Collections.unmodifiableList(tree), size);
    }

    synchronized byte[] blob(String repo, String id) {
        return (byte[]) entries.get(key(repo, "blob", id));
    }

    synchronized void putBlob(String repo, String id, byte[] data) {
        if (data.length > MAX_BLOB_BYTES) return;
        put(key(repo, "blob", id), data, data.length + 64L);
    }

    private void put(String key, Object value, long size) {
        if (size > maxBytes) return;
        Object old = entries.put(key, value);
        if (old != null) bytes -= sizeOf(old);
        bytes += size;
        for (Iterator<Map.Entry<String, Object>> it = entries.entrySet().iterator(); bytes > maxBytes && it.hasNext(); ) {
            Map.Entry<String, Object> e = it.next();
            if (e.getKey().equals(key)) continue;
            bytes -= sizeOf(e.getValue());
            it.remove();
        }
    }

    private static long sizeOf(Object value) {
        if (value instanceof byte[]) return ((byte[]) value).length + 64L;
        long size = 64;
        for (Object o : (List<?>) value) size += 2L * ((GitRemoteClient.TreeEntry) o).path().length() + 96;
        return size;
    }
}
