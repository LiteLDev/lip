package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.Semaphore;
import java.util.concurrent.SynchronousQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

/** Background work of operations on daemon threads that end when idle, and work shared between callers. */
final class Parallel {
    /** The tasks of one operation that run at once. */
    static final int PER_OPERATION = 6;
    /** The background tasks of all operations of the process. */
    private static final Semaphore PROCESS = new Semaphore(24);
    private static final AtomicInteger THREADS = new AtomicInteger();
    private static final ThreadPoolExecutor POOL = new ThreadPoolExecutor(0, Integer.MAX_VALUE, 10, TimeUnit.SECONDS,
            new SynchronousQueue<Runnable>(), r -> {
                Thread t = new Thread(r, "lip-worker-" + THREADS.incrementAndGet());
                t.setDaemon(true);
                return t;
            });

    private Parallel() {
    }

    interface Task {
        void run() throws PackageException;
    }

    static void spawn(Runnable r) {
        POOL.execute(r);
    }

    /**
     * Runs the tasks, at most {@link #PER_OPERATION} at once, and returns when all have ended: the failure of each, or
     * null. Once {@code cancel} is cancelled the tasks not begun fail with that.
     */
    static Exception[] all(List<Task> tasks, Cancel cancel) {
        Exception[] failures = new Exception[tasks.size()];
        AtomicInteger next = new AtomicInteger();
        Runnable worker = () -> {
            for (int i; (i = next.getAndIncrement()) < failures.length; ) {
                try {
                    PackageException.checkCancel(cancel);
                    tasks.get(i).run();
                } catch (PackageException | RuntimeException e) {
                    failures[i] = e;
                } catch (Error e) {
                    failures[i] = new RuntimeException(e);
                }
            }
        };
        List<CountDownLatch> helpers = new ArrayList<>();
        for (int i = 1; i < Math.min(PER_OPERATION, tasks.size()) && PROCESS.tryAcquire(); i++) {
            CountDownLatch done = new CountDownLatch(1);
            try {
                spawn(() -> {
                    try {
                        worker.run();
                    } finally {
                        PROCESS.release();
                        done.countDown();
                    }
                });
            } catch (RuntimeException | Error e) {
                PROCESS.release();
                break;
            }
            helpers.add(done);
        }
        worker.run();
        for (CountDownLatch h : helpers) join(h);
        return failures;
    }

    /** {@link #all}, throwing the failure of the earliest task that failed. */
    static void each(List<Task> tasks, Cancel cancel) throws PackageException {
        for (Exception e : all(tasks, cancel)) {
            if (e instanceof PackageException) throw (PackageException) e;
            if (e != null) throw (RuntimeException) e;
        }
    }

    static void join(CountDownLatch l) {
        boolean interrupted = false;
        while (true) {
            try {
                l.await();
                break;
            } catch (InterruptedException e) {
                interrupted = true;
            }
        }
        if (interrupted) Thread.currentThread().interrupt();
    }

    /** Sleeps {@code millis}; fails when {@code cancel} is cancelled. */
    static void sleep(long millis, Cancel cancel) throws PackageException {
        CountDownLatch wake = new CountDownLatch(1);
        try (Cancel.Handle ignored = onCancel(cancel, wake::countDown)) {
            wake.await(millis, TimeUnit.MILLISECONDS);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            throw new PackageException(PackageException.Kind.CANCELLED, "The task was cancelled");
        }
        PackageException.checkCancel(cancel);
    }

    static Cancel.Handle onCancel(Cancel cancel, Runnable r) {
        return cancel == null ? () -> { } : cancel.onCancel(r);
    }

    interface Work<T> {
        T run(Cancel cancel) throws PackageException;
    }

    /**
     * Work in progress in the process, by key: callers that ask for the same key share one run. A caller that is
     * cancelled leaves alone; the run is cancelled, and waited for, when every caller has left.
     */
    static final class Flights<T> {
        private final Map<String, Flight<T>> running = new HashMap<>();

        T run(String key, Cancel cancel, Work<T> work) throws PackageException {
            while (true) {
                PackageException.checkCancel(cancel);
                Flight<T> f;
                boolean lead = false;
                synchronized (running) {
                    f = running.get(key);
                    if (f == null) {
                        running.put(key, f = new Flight<>());
                        lead = true;
                    }
                    f.waiters++;
                }
                if (lead) {
                    Flight<T> mine = f;
                    try {
                        spawn(() -> {
                            try {
                                mine.result = work.run(mine.cancel);
                            } catch (Throwable e) {
                                mine.failure = e;
                            } finally {
                                synchronized (running) {
                                    if (running.get(key) == mine) running.remove(key);
                                    mine.done = true;
                                    running.notifyAll();
                                }
                            }
                        });
                    } catch (RuntimeException | Error e) {
                        synchronized (running) {
                            running.remove(key);
                            f.failure = e;
                            f.done = true;
                            running.notifyAll();
                        }
                    }
                }
                wait(key, f, cancel);
                Throwable e = f.failure;
                if (e == null) return f.result;
                if (e instanceof PackageException) {
                    PackageException p = (PackageException) e;
                    if (!lead && (p.kind == PackageException.Kind.CANCELLED || p.kind == PackageException.Kind.TIMEOUT)) continue;
                    throw p;
                }
                if (e instanceof RuntimeException) throw (RuntimeException) e;
                throw (Error) e;
            }
        }

        private void wait(String key, Flight<T> f, Cancel cancel) throws PackageException {
            Runnable wake = () -> {
                synchronized (running) {
                    running.notifyAll();
                }
            };
            try (Cancel.Handle ignored = onCancel(cancel, wake)) {
                boolean last;
                synchronized (running) {
                    try {
                        while (!f.done && (cancel == null || !cancel.isCancelled())) running.wait();
                    } catch (InterruptedException e) {
                        Thread.currentThread().interrupt();
                    }
                    if (f.done) return;
                    last = --f.waiters == 0;
                    if (last && running.get(key) == f) running.remove(key);
                }
                if (last) {
                    try {
                        f.cancel.cancel();
                    } catch (RuntimeException ignored2) {
                    }
                    boolean interrupted = false;
                    synchronized (running) {
                        while (!f.done) {
                            try {
                                running.wait();
                            } catch (InterruptedException e) {
                                interrupted = true;
                            }
                        }
                    }
                    if (interrupted) Thread.currentThread().interrupt();
                }
                PackageException.checkCancel(cancel);
                throw new PackageException(PackageException.Kind.CANCELLED, "The task was cancelled");
            }
        }
    }

    private static final class Flight<T> {
        final Cancel cancel = new Cancel();
        int waiters;
        boolean done;
        T result;
        Throwable failure;
    }
}
