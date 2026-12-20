package org.levimc.lip.engine;

import java.util.Objects;

/** Options for install, update, uninstall and setup (protocol/lip-sdk.3.scd, "engine"). */
public final class OperationOptions {
    private final boolean dryRun;
    private final boolean ignoreScripts;
    private final boolean noDependencies;

    public OperationOptions(boolean dryRun, boolean ignoreScripts, boolean noDependencies) {
        this.dryRun = dryRun;
        this.ignoreScripts = ignoreScripts;
        this.noDependencies = noDependencies;
    }

    public boolean dryRun() { return dryRun; }
    public boolean ignoreScripts() { return ignoreScripts; }
    public boolean noDependencies() { return noDependencies; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof OperationOptions)) return false;
        OperationOptions other = (OperationOptions) o;
        return dryRun == other.dryRun && ignoreScripts == other.ignoreScripts && noDependencies == other.noDependencies;
    }

    @Override
    public int hashCode() {
        return Objects.hash(dryRun, ignoreScripts, noDependencies);
    }
}
