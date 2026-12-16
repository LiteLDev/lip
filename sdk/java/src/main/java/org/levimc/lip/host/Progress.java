package org.levimc.lip.host;

import java.util.Locale;

/**
 * The progress of one bar of an operation (lip-sdk(3), "Progress"): {@code current} of {@code total} {@link Unit}s of
 * the {@link Stage} of the package {@code pkg}, where a {@code total} of 0 is unknown.
 */
public final class Progress {
    /** What an operation is doing. */
    public enum Stage {
        TASK, RESOLVE, GIT_FETCH, DOWNLOAD, EXTRACT, PLACE, SCRIPTS, REMOVE, CACHE_CLEAN;

        /** Its name in lip-sdk(3), such as {@code git_fetch}. */
        public String value() {
            return name().toLowerCase(Locale.ROOT);
        }
    }

    /** What {@code current} and {@code total} count. */
    public enum Unit {
        PACKAGES, OBJECTS, BLOBS, BYTES, FILES, COMMANDS;

        /** Its name in lip-sdk(3), such as {@code bytes}. */
        public String value() {
            return name().toLowerCase(Locale.ROOT);
        }
    }

    private final String id;

    /** The bar: the same id for every report of one piece of work. */
    public String id() {
        return id;
    }

    private final Stage stage;

    public Stage stage() {
        return stage;
    }

    private final String pkg;

    /** The package or source the bar is about; "" for none. */
    public String pkg() {
        return pkg;
    }

    private final Unit unit;

    public Unit unit() {
        return unit;
    }

    private final long current;

    public long current() {
        return current;
    }

    private final long total;

    /** 0 when unknown. */
    public long total() {
        return total;
    }

    private final boolean done;

    /** Whether the bar is finished. */
    public boolean done() {
        return done;
    }

    public Progress(String id, Stage stage, String pkg, Unit unit, long current, long total, boolean done) {
        this.id = id == null ? "" : id;
        this.stage = stage;
        this.pkg = pkg == null ? "" : pkg;
        this.unit = unit;
        this.current = current;
        this.total = Math.max(0, total);
        this.done = done;
    }

    @Override
    public String toString() {
        return id + " " + stage.value() + " " + pkg + " " + current + "/" + total + " " + unit.value() + (done ? " done" : "");
    }
}
