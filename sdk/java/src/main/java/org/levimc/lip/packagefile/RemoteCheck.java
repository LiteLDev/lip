package org.levimc.lip.packagefile;

/** What a check that reads the network found ({@link DependencyChecks}). */
final class RemoteCheck {
    public final RemoteStatus status;

    public final RemoteReason reason;

    /** What {@link #reason} says it is; may be null. */
    public final String detail;

    public RemoteCheck(RemoteStatus status, RemoteReason reason, String detail) {
        this.status = status;
        this.reason = reason;
        this.detail = detail;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof RemoteCheck)) return false;
        RemoteCheck c = (RemoteCheck) o;
        return status == c.status && reason == c.reason && java.util.Objects.equals(detail, c.detail);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(status, reason, detail);
    }

    @java.lang.Override
    public String toString() {
        return "RemoteCheck(" + status + ", " + reason + ", " + detail + ")";
    }
}
