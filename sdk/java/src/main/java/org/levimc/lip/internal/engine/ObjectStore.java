package org.levimc.lip.internal.engine;

import java.util.Iterator;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Immutable git objects and the package files read from commits, kept in memory for every engine of the process
 * up to a bound; the least recently used go first. Writes no file.
 */
final class ObjectStore {
    private static final long MAX_BYTES = Math.max(8L << 20, Math.min(64L << 20, Runtime.getRuntime().maxMemory() / 8));
    private static final long MAX_ENTRY = 4L << 20;

    private static final class Item {
        final Object value;
        final long size;

        Item(Object value, long size) {
            this.value = value;
            this.size = size;
        }
    }

    private static final LinkedHashMap<String, Item> ITEMS = new LinkedHashMap<>(64, 0.75f, true);
    private static long bytes;

    private ObjectStore() {
    }

    @SuppressWarnings("unchecked")
    static <T> T get(String key) {
        synchronized (ITEMS) {
            Item i = ITEMS.get(key);
            return i == null ? null : (T) i.value;
        }
    }

    static void put(String key, Object value, long size) {
        if (size > MAX_ENTRY) return;
        size += 128 + 2L * key.length();
        synchronized (ITEMS) {
            Item old = ITEMS.put(key, new Item(value, size));
            if (old != null) bytes -= old.size;
            bytes += size;
            for (Iterator<Map.Entry<String, Item>> it = ITEMS.entrySet().iterator(); bytes > MAX_BYTES && it.hasNext(); ) {
                bytes -= it.next().getValue().size;
                it.remove();
            }
        }
    }

    static void clear() {
        synchronized (ITEMS) {
            ITEMS.clear();
            bytes = 0;
        }
    }
}
