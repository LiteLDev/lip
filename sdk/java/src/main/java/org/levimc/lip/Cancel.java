package org.levimc.lip;

import java.util.ArrayList;
import java.util.List;
import java.util.Timer;
import java.util.TimerTask;

/**
 * Cancellation token passed as the last parameter of every I/O operation (protocol/lip-sdk.3.scd, "Cancellation").
 * When cancelled, {@link #check()} throws {@link LipException} with {@link ErrorCodes#ERR_PKG_TASK_CANCELLED}.
 */
public final class Cancel {
    private static final Timer TIMER = new Timer("package-timeouts", true);
    private static final int NONE = 0;
    private static final int CANCELLED = 1;
    private static final int TIMEOUT = 2;

    private final List<Runnable> actions = new ArrayList<>();
    private volatile int reason = NONE;

    public interface Handle extends AutoCloseable {
        @Override
        void close();
    }

    public Cancel() {
    }

    public void cancel() {
        RuntimeException e = fire(CANCELLED);
        if (e != null) throw e;
    }

    public Cancel withTimeout(long millis) {
        TIMER.schedule(new TimerTask() {
            @Override
            public void run() {
                fire(TIMEOUT);
            }
        }, millis);
        return this;
    }

    public boolean isCancelled() {
        return reason != NONE;
    }

    public void check() throws LipException {
        int r = reason;
        if (r != NONE) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED,
                    r == TIMEOUT ? "The task timed out" : "The task was cancelled");
        }
    }

    public Handle onCancel(Runnable action) {
        boolean now;
        synchronized (this) {
            now = reason != NONE;
            if (!now) actions.add(action);
        }
        if (now) action.run();
        return () -> {
            synchronized (this) {
                actions.remove(action);
            }
        };
    }

    private RuntimeException fire(int kind) {
        List<Runnable> run;
        synchronized (this) {
            if (reason != NONE) return null;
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
