// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/**
 * One measured progress record reported to {@link Reporter}: field {@code package} is spelled {@link #pkg()} in Java.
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
