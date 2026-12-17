package org.levimc.lip.catalog;

import java.util.Objects;

/** Installed state of a package or loader in a workspace (prot/lip-sdk.3.scd, "catalog"). */
public final class InstallState {
    private final boolean installed;
    private final boolean explicit;
    private final String version;
    private final String error;

    public InstallState(boolean installed, boolean explicit, String version, String error) {
        this.installed = installed;
        this.explicit = explicit;
        this.version = version;
        this.error = error;
    }

    public boolean installed() { return installed; }
    public boolean explicit() { return explicit; }
    public String version() { return version; }
    public String error() { return error; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InstallState)) return false;
        InstallState s = (InstallState) o;
        return installed == s.installed && explicit == s.explicit
                && Objects.equals(version, s.version) && Objects.equals(error, s.error);
    }

    @Override
    public int hashCode() {
        return Objects.hash(installed, explicit, version, error);
    }
}
