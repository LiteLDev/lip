package org.levimc.lip.modconfig;

/** The result of a change. */
public final class CheckResult {
    String reason;

    /** Why the change is not taken, in English; null when it is. */
    public String reason() {
        return reason;
    }

    boolean nullRejected;

    /** Whether it is not taken because TOML holds no null. */
    public boolean nullRejected() {
        return nullRejected;
    }

    Report report = Report.empty();

    public Report report() {
        return report;
    }
}
