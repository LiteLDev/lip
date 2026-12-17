package org.levimc.lip.modconfig;

/** Result of {@link ModConfig#check}: {@link #reason()} is null when the change is accepted. */
public final class CheckResult {
    String reason;
    boolean nullRejected;
    Report report = Report.empty();

    CheckResult() {
    }

    public CheckResult(String reason, Report report) {
        this.reason = reason;
        this.report = report == null ? Report.empty() : report;
    }

    public String reason() {
        return reason;
    }

    boolean nullRejected() {
        return nullRejected;
    }

    public Report report() {
        return report;
    }
}
