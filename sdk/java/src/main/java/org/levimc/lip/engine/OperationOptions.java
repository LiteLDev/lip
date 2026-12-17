package org.levimc.lip.engine;

/** The options of an operation (cli 5.1-5.3); all off by default. */
public final class OperationOptions {
    private boolean dryRun, ignoreScripts, noDependencies;

    public OperationOptions() {
    }

    /**
     * A dry run (lip(1), "Dry run"): resolves and returns the plan, takes no lock, changes no file and asks the
     * host to install no game; it asks the confirmer nothing.
     */
    public OperationOptions dryRun(boolean on) {
        dryRun = on;
        return this;
    }

    /** Runs no hook command (lip-workspace(7), "Confirming hook commands"). */
    public OperationOptions ignoreScripts(boolean on) {
        ignoreScripts = on;
        return this;
    }

    /**
     * Leaves dependencies out: installs, updates or uninstalls the packages the arguments name only, keeping every
     * other installed package, and may uninstall a package that is not explicitly installed. The workspace may then
     * miss dependencies.
     */
    public OperationOptions noDependencies(boolean on) {
        noDependencies = on;
        return this;
    }

    public boolean dryRun() {
        return dryRun;
    }

    public boolean ignoreScripts() {
        return ignoreScripts;
    }

    public boolean noDependencies() {
        return noDependencies;
    }
}
