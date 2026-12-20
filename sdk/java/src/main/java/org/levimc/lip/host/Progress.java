package org.levimc.lip.host;

import java.util.Locale;

/**
 * One measured progress record reported to {@link Reporter} (protocol/lip-sdk.3.scd, "Progress"): field {@code package} is
 * spelled {@link #pkg()} in Java.
 */
public final class Progress {
    private final String id;
    private final ProgressStage stage;
    private final String pkg;
    private final ProgressUnit unit;
    private final long current;
    private final long total;
    private final boolean done;

    public Progress(String id, ProgressStage stage, String pkg, ProgressUnit unit,
            long current, long total, boolean done) {
        this.id = id == null ? "" : id;
        this.stage = stage;
        this.pkg = pkg == null ? "" : pkg;
        this.unit = unit;
        this.current = current;
        this.total = Math.max(0, total);
        this.done = done;
    }

    public String id() {
        return id;
    }

    public ProgressStage stage() {
        return stage;
    }

    public String pkg() {
        return pkg;
    }

    public ProgressUnit unit() {
        return unit;
    }

    public long current() {
        return current;
    }

    public long total() {
        return total;
    }

    public boolean done() {
        return done;
    }

    @Override
    public String toString() {
        String s = stage == null ? "" : stage.name().toLowerCase(Locale.ROOT);
        String u = unit == null ? "" : unit.name().toLowerCase(Locale.ROOT);
        return id + " " + s + " " + pkg + " " + current + "/" + total + " " + u + (done ? " done" : "");
    }
}
