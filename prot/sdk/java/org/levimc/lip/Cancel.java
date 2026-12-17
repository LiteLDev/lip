// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip;

import org.levimc.lip.engine.PackageException;

/**
 * A cancellation token for one task: {@link #cancel()} or a timeout makes {@link #check()} fail and
 * runs the registered actions (aborting network calls, killing hook processes).
 */
public final class Cancel {
    /** A registration of {@link #onCancel}; closing it unregisters the action. */
    public interface Handle extends AutoCloseable {
        void close();
    }

    public Cancel() { throw new UnsupportedOperationException(); }

    /**
     * Fires the token with {@code CANCELLED}: runs every registered action, each even when another throws, then
     * throws the first {@link RuntimeException} of them (the others suppressed in it).
     */
    public void cancel() { throw new UnsupportedOperationException(); }

    /**
     * Fires the token with {@code TIMEOUT} after {@code millis}, on a timer thread shared by every token; returns this
     * token. Every registered action runs even when another throws, and what they throw is dropped there.
     */
    public Cancel withTimeout(long millis) { throw new UnsupportedOperationException(); }

    public boolean isCancelled() { throw new UnsupportedOperationException(); }

    /** Why the token fired ({@code CANCELLED} or {@code TIMEOUT}); null while it has not. */
    public PackageException.Kind reason() { throw new UnsupportedOperationException(); }

    /** Throws {@code CANCELLED} or {@code TIMEOUT} once the token fired. */
    public void check() throws PackageException { throw new UnsupportedOperationException(); }

    /** Runs {@code action} when the token fires (at once when it already did). */
    public Handle onCancel(Runnable action) { throw new UnsupportedOperationException(); }
}
