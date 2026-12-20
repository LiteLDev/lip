// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip;

/**
 * Cancellation token passed as the last parameter of every I/O operation (protocol/lip-sdk.3.scd, "Cancellation").
 * When cancelled, {@link #check()} throws {@link LipException} with {@link ErrorCodes#ERR_PKG_TASK_CANCELLED}.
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
