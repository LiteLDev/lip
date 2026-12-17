package org.levimc.lip.engine;

import java.util.List;

import org.levimc.lip.host.Progress;
import org.levimc.lip.host.Reporter;

/** A Reporter of tests that adds each message to a list, after its level when {@code leveled} ("INFO ...", "WARN ..."). */
public final class TestReporter implements Reporter {
    private final List<String> out;
    private final boolean leveled;

    private TestReporter(List<String> out, boolean leveled) {
        this.out = out;
        this.leveled = leveled;
    }

    /** Adds each message to {@code messages}. */
    public static Reporter to(List<String> messages) {
        return new TestReporter(messages, false);
    }

    /** Adds each message to {@code lines} after its level. */
    public static Reporter leveled(List<String> lines) {
        return new TestReporter(lines, true);
    }

    private void add(String level, String message) {
        out.add(leveled ? level + " " + message : message);
    }

    @Override
    public void info(String message) {
        add("INFO", message);
    }

    @Override
    public void success(String message) {
        add("INFO", message);
    }

    @Override
    public void warning(String message) {
        add("WARN", message);
    }

    @Override
    public void error(String message) {
        add("ERROR", message);
    }

    @Override
    public void progress(Progress progress) {
    }
}
