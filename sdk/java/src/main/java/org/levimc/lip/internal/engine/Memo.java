package org.levimc.lip.internal.engine;

import org.levimc.lip.Progress;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.HostInternals;

import java.io.Closeable;
import java.io.File;
import java.io.IOException;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

/**
 * What one operation has read: version tags, package files and archives. The preparation of a concurrent operation
 * fills it and the operation under the lock reuses it (lip-sdk(3), "Concurrent operations").
 */
final class Memo implements Closeable {
    final Map<String, Object> refs = new ConcurrentHashMap<>();
    final Map<String, Object> providedVersions = new ConcurrentHashMap<>();
    final Map<String, Resolver.Read> reads = new ConcurrentHashMap<>();
    final Map<String, Archive> assets = new ConcurrentHashMap<>();
    final Map<String, Boolean> filter = new ConcurrentHashMap<>();
    final Storage storage;
    /** The name of the host in messages. */
    String appName = HostInternals.DEFAULT_APP_NAME;
    /** Whether a host's SourceProvider may be called from several threads. */
    boolean concurrent;
    /** Whether the operation prepares without the lock. */
    boolean preparing;
    private final List<Closeable> opened = new ArrayList<>();

    Memo(File cacheDir) {
        storage = new Storage(cacheDir);
    }

    void hold(Closeable c) {
        if (c == null) return;
        synchronized (opened) {
            opened.add(c);
        }
    }

    /**
     * Forgets what failed and what was read from local files, which may change until the lock is held; after a
     * failed preparation also the version lists, which may have caused the failure.
     */
    void settle(boolean failed) {
        preparing = false;
        if (failed) {
            refs.clear();
            providedVersions.clear();
        }
        refs.values().removeIf(v -> v instanceof PackageException);
        providedVersions.values().removeIf(v -> v instanceof PackageException);
        reads.values().removeIf(r -> r.failure != null || r.local);
    }

    /** The tag lists read. */
    Map<String, Object> tags() {
        Map<String, Object> out = new HashMap<>();
        for (Map.Entry<String, Object> e : refs.entrySet()) if (!(e.getValue() instanceof PackageException)) out.put(e.getKey(), e.getValue());
        return out;
    }

    @Override
    public void close() {
        List<Closeable> all;
        synchronized (opened) {
            all = new ArrayList<>(opened);
            opened.clear();
        }
        for (int i = all.size() - 1; i >= 0; i--) {
            try {
                all.get(i).close();
            } catch (IOException | RuntimeException ignored) {
            }
        }
        assets.clear();
        reads.clear();
        storage.close();
    }

    /** The reporter of one operation: one call at a time, only progress while preparing, and no bar left open. */
    static final class Reports implements Reporter {
        private final Reporter to;
        private final Map<String, Progress> open = new java.util.LinkedHashMap<>();
        private boolean quiet, closed;

        Reports(Reporter to) {
            this.to = to;
        }

        synchronized void quiet(boolean on) {
            quiet = on;
        }

        @Override public synchronized void info(String m) { if (!quiet && !closed) to.info(m); }
        @Override public synchronized void success(String m) { if (!quiet && !closed) to.success(m); }
        @Override public synchronized void warning(String m) { if (!quiet && !closed) to.warning(m); }
        @Override public synchronized void error(String m) { if (!quiet && !closed) to.error(m); }

        @Override
        public synchronized void progress(Progress p) {
            if (closed) return;
            if (p.done()) open.remove(p.id());
            else open.put(p.id(), p);
            to.progress(p);
        }

        /** Ends the bars still open. */
        synchronized void endBars() {
            List<Progress> left = new ArrayList<>(open.values());
            open.clear();
            for (Progress p : left) {
                try {
                    to.progress(new Progress(p.id(), p.stage(), p.pkg(), p.unit(), p.current(), p.total(), true));
                } catch (RuntimeException ignored) {
                }
            }
        }

        synchronized void close() {
            endBars();
            closed = true;
        }
    }
}
