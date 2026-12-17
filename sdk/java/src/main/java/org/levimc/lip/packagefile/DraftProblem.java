package org.levimc.lip.packagefile;

import java.util.Objects;

/**
 * A problem of a value of a {@link PackageDraft}: its kind, and what the interface adds to it, such as the reason of a
 * library, in English, or the value it names (null for none).
 */
final class DraftProblem {
    public final DraftProblemKind kind;

    public final String detail;

    public DraftProblem(DraftProblemKind kind, String detail) {
        this.kind = kind;
        this.detail = detail;
    }

    public DraftProblem(DraftProblemKind kind) {
        this(kind, null);
    }

    @java.lang.Override
    public boolean equals(Object o) {
        return o instanceof DraftProblem && kind == ((DraftProblem) o).kind && Objects.equals(detail, ((DraftProblem) o).detail);
    }

    @java.lang.Override
    public int hashCode() {
        return Objects.hash(kind, detail);
    }

    @java.lang.Override
    public String toString() {
        return detail == null ? kind.toString() : kind + " (" + detail + ")";
    }
}
