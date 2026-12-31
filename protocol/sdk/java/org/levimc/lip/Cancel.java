// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/**
 * Cancellation token passed as the last parameter of every I/O operation. When cancelled, {@link #check()} throws
 * {@link LipException} with {@link ErrorCodes#ERR_PKG_TASK_CANCELLED}.
 */
public final class Cancel {
    public interface Handle extends AutoCloseable {
        void close();
    }

    public Cancel() { throw new UnsupportedOperationException(); }

    public void cancel() { throw new UnsupportedOperationException(); }

    public Cancel withTimeout(long millis) { throw new UnsupportedOperationException(); }

    public boolean isCancelled() { throw new UnsupportedOperationException(); }

    public void check() throws LipException { throw new UnsupportedOperationException(); }

    public Handle onCancel(Runnable action) { throw new UnsupportedOperationException(); }
}
