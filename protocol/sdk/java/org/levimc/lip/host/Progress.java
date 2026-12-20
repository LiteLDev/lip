// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

/**
 * One measured progress record reported to {@link Reporter} (protocol/lip-sdk.3.scd, "Progress"): field {@code package} is
 * spelled {@link #pkg()} in Java.
 */
public final class Progress {
    public Progress(String id, ProgressStage stage, String pkg, ProgressUnit unit,
            long current, long total, boolean done) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public ProgressStage stage() { throw new UnsupportedOperationException(); }

    public String pkg() { throw new UnsupportedOperationException(); }

    public ProgressUnit unit() { throw new UnsupportedOperationException(); }

    public long current() { throw new UnsupportedOperationException(); }

    public long total() { throw new UnsupportedOperationException(); }

    public boolean done() { throw new UnsupportedOperationException(); }
}
