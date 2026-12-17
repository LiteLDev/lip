package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;

import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;

/** Cancel: every action runs when one throws, and a throwing action does not end the shared timer. */
public class CancelTest {
    @Test
    public void cancelRunsEveryActionAndThrowsTheFirstFailure() {
        Cancel c = new Cancel();
        List<String> ran = new CopyOnWriteArrayList<>();
        RuntimeException first = new IllegalStateException("first");
        RuntimeException second = new IllegalArgumentException("second");
        c.onCancel(() -> {
            ran.add("a");
            throw first;
        });
        c.onCancel(() -> {
            ran.add("b");
            throw second;
        });
        c.onCancel(() -> ran.add("c"));
        try {
            c.cancel();
            fail("the failure of an action");
        } catch (RuntimeException e) {
            assertSame(first, e);
            assertEquals(1, e.getSuppressed().length);
            assertSame(second, e.getSuppressed()[0]);
        }
        assertEquals(List.of("a", "b", "c"), ran);
        assertTrue(c.isCancelled());
        try {
            c.check();
            fail("expected LipException");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_TASK_CANCELLED, e.code());
        }
        c.cancel(); // once fired, nothing runs again
        assertEquals(3, ran.size());
    }

    @Test
    public void aThrowingActionOnTimeoutKeepsTheTimer() throws Exception {
        CountDownLatch rest = new CountDownLatch(1);
        Cancel failing = new Cancel();
        failing.onCancel(() -> {
            throw new IllegalStateException("on the timer thread");
        });
        failing.onCancel(rest::countDown);
        failing.withTimeout(1);
        assertTrue("the other action ran", rest.await(10, TimeUnit.SECONDS));
        assertTrue(failing.isCancelled());
        try {
            failing.check();
            fail("expected LipException");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_TASK_CANCELLED, e.code());
        }
        // A later timeout of another token still fires: the shared timer thread is alive.
        CountDownLatch later = new CountDownLatch(1);
        Cancel next = new Cancel();
        next.onCancel(later::countDown);
        next.withTimeout(1);
        assertTrue("a later timeout fired", later.await(10, TimeUnit.SECONDS));
    }
}
