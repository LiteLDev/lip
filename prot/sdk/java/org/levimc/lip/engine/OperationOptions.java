// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/** The options of an operation (cli 5.1-5.3); all off by default. */
public final class OperationOptions {
    public OperationOptions() { throw new UnsupportedOperationException(); }

    /**
     * A dry run (prot/lip.1.scd, "Dry run"): resolves and returns the plan, takes no lock, changes no file and asks
     * the host to install no game; it asks the confirmer nothing.
     */
    public OperationOptions dryRun(boolean on) { throw new UnsupportedOperationException(); }

    /** Runs no hook command (prot/lip-workspace.7.scd, "Confirming hook commands"). */
    public OperationOptions ignoreScripts(boolean on) { throw new UnsupportedOperationException(); }

    /**
     * Leaves dependencies out: installs, updates or uninstalls the packages the arguments name only, keeping every
     * other installed package, and may uninstall a package that is not explicitly installed. The workspace may then
     * miss dependencies.
     */
    public OperationOptions noDependencies(boolean on) { throw new UnsupportedOperationException(); }

    public boolean dryRun() { throw new UnsupportedOperationException(); }

    public boolean ignoreScripts() { throw new UnsupportedOperationException(); }

    public boolean noDependencies() { throw new UnsupportedOperationException(); }
}
