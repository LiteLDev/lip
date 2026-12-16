package org.levimc.lip;

import org.levimc.lip.engine.PackageException;

import java.util.ArrayList;
import java.util.List;
import java.util.Timer;
import java.util.TimerTask;

/**
 * A cancellation token for one task: {@link #cancel()} or a timeout makes {@link #check()} fail and
 * runs the registered actions (aborting network calls, killing hook processes).
 */
public final class Cancel {
    private static final Timer TIMER = new Timer("package-timeouts", true);
    private final List<Runnable> actions = new ArrayList<>();
    private volatile PackageException.Kind reason;

    /**
     * Fires the token with {@code CANCELLED}: runs every registered action, each even when another throws, then
     * throws the first {@link RuntimeException} of them (the others suppressed in it).
     */
    public void cancel() {
        RuntimeException e = fire(PackageException.Kind.CANCELLED);
        if (e != null) throw e;
    }

    /**
     * Fires the token with {@code TIMEOUT} after {@code millis}, on a timer thread shared by every token; returns this
     * token. Every registered action runs even when another throws, and what they throw is dropped there.
     */
    public Cancel withTimeout(long millis) {
        TIMER.schedule(new TimerTask() {
            @Override
            public void run() {
                // A throw here would end the shared timer thread, and so every later timeout of the process.
                fire(PackageException.Kind.TIMEOUT);
            }
        }, millis);
        return this;
    }

    public boolean isCancelled() {
        return reason != null;
    }

    /** Why the token fired ({@code CANCELLED} or {@code TIMEOUT}); null while it has not. */
    public PackageException.Kind reason() {
        return reason;
    }

    /** Throws {@code CANCELLED} or {@code TIMEOUT} once the token fired. */
    public void check() throws PackageException {
        PackageException.Kind k = reason;
        if (k != null) {
            throw new PackageException(k, k == PackageException.Kind.TIMEOUT ? "The task timed out" : "The task was cancelled");
        }
    }

    /** A registration of {@link #onCancel}; closing it unregisters the action. */
    public interface Handle extends AutoCloseable {
        @Override
        void close();
    }

    /** Runs {@code action} when the token fires (at once when it already did). */
    public Handle onCancel(Runnable action) {
        boolean now;
        synchronized (this) {
            now = reason != null;
            if (!now) actions.add(action);
        }
        if (now) action.run();
        return () -> {
            synchronized (this) {
                actions.remove(action);
            }
        };
    }

    /** Fires the token, runs each action and returns the first RuntimeException of them (null when none threw). */
    private RuntimeException fire(PackageException.Kind kind) {
        List<Runnable> run;
        synchronized (this) {
            if (reason != null) return null;
            reason = kind;
            run = new ArrayList<>(actions);
            actions.clear();
        }
        RuntimeException first = null;
        for (Runnable r : run) {
            try {
                r.run();
            } catch (RuntimeException e) {
                if (first == null) first = e;
                else first.addSuppressed(e);
            }
        }
        return first;
    }
}
